import { Upload, type UploadOptions } from "tus-js-client";

import type { ApiUploadSession, UploadProgress } from "@/lib/api/client";
import { ApiError, createApiErrorFromFailure, CLIENT_ERROR_CODES } from "@/lib/api/errors";

/**
 * L3.2a (decisions A1, A2): a video file goes to its reserved, one-time upload address with the resumable upload
 * protocol tus 1.0.0 (`tus-js-client`), both to the API's own development address (the fake provider) and to the video
 * provider's (Cloudflare Stream), so development and the end-to-end tests exercise the browser flow production uses.
 *
 * - The address was created for the file's exact length when it was reserved, so the upload never creates one:
 *   `HEAD` asks how many bytes arrived (0 at first, more after an interruption), then `PATCH` sends the rest.
 * - Chunks of 50 MiB (52,428,800 bytes): Cloudflare's recommended size, a multiple of 256 KiB and above its 5 MiB
 *   minimum; only the last chunk is smaller.
 * - The address is a credential: it is never stored (`storeFingerprintForResuming: false`), only kept in memory while
 *   this page uploads.
 * - The session (cookies, the anti-forgery token, the page language) goes only to the API's own address. A provider's
 *   address (absolute `https`) gets no cookie and no header of ours.
 */

/** Cloudflare Stream's recommended tus chunk size (a multiple of 256 KiB, at least 5 MiB). */
export const VIDEO_UPLOAD_CHUNK_BYTES = 52_428_800;

/** Network failures and 5xx answers are retried after these delays (the server's offset decides where to go on). */
export const VIDEO_UPLOAD_RETRY_DELAYS: readonly number[] = [0, 1_000, 3_000, 5_000];

/** Where a reserved upload goes: the API's own (relative) path, or a provider's absolute `https` address. */
export type VideoUploadTarget =
  | { readonly kind: "api"; readonly path: string }
  | { readonly kind: "provider"; readonly url: string };

/** The part of `tus-js-client`'s `Upload` this module uses (tests inject a fake). */
export type TusUpload = { start(): void; abort(shouldTerminate?: boolean): Promise<void> };
export type TusUploadFactory = (file: File, options: UploadOptions) => TusUpload;

export type VideoUploadOptions = {
  onProgress?: (progress: UploadProgress) => void;
  signal?: AbortSignal;
};

/** Sends a file to its reserved upload address; rejects with an `ApiError` (`client.aborted` when cancelled). */
export type VideoUploader = (
  target: VideoUploadTarget,
  file: File,
  options?: VideoUploadOptions,
) => Promise<void>;

const defaultTus: TusUploadFactory = (file, options) => new Upload(file, options);

export function createVideoUploader(dependencies: {
  session: ApiUploadSession;
  tus?: TusUploadFactory;
}): VideoUploader {
  const { session } = dependencies;
  const tus = dependencies.tus ?? defaultTus;

  return async function uploadVideo(target, file, { onProgress, signal } = {}) {
    const attempt = async (): Promise<void> => {
      if (signal?.aborted) throw aborted();
      const own = target.kind === "api";
      const headers = own ? await session.headers(target.path) : {};
      if (signal?.aborted) throw aborted();

      await new Promise<void>((resolve, reject) => {
        let settled = false;
        const finish = (outcome: () => void) => {
          if (settled) return;
          settled = true;
          signal?.removeEventListener("abort", onAbort);
          outcome();
        };
        const upload = tus(file, {
          uploadUrl: own ? session.url(target.path) : target.url,
          chunkSize: VIDEO_UPLOAD_CHUNK_BYTES,
          retryDelays: [...VIDEO_UPLOAD_RETRY_DELAYS],
          storeFingerprintForResuming: false,
          removeFingerprintOnSuccess: false,
          headers,
          // Cookies only for the API's own address; tus-js-client uses XMLHttpRequest in browsers.
          onBeforeRequest: (request) => {
            const xhr = request.getUnderlyingObject() as { withCredentials?: boolean } | undefined;
            if (xhr && typeof xhr === "object") xhr.withCredentials = own;
          },
          onProgress: (loaded, total) => onProgress?.({ loaded, total }),
          onSuccess: () => finish(resolve),
          onError: (error) => finish(() => reject(toApiError(error, own))),
        });
        function onAbort() {
          finish(() => reject(aborted()));
          void upload.abort(false).catch(() => undefined);
        }
        signal?.addEventListener("abort", onAbort, { once: true });
        upload.start();
      });
    };

    try {
      await attempt();
    } catch (error) {
      // The API's own address: once more after a refreshed session or a renewed anti-forgery token, as every request.
      if (
        target.kind !== "api" ||
        !(error instanceof ApiError) ||
        signal?.aborted ||
        !(await session.shouldRetry(error, target.path))
      ) {
        throw error;
      }
      await attempt();
    }
  };
}

function aborted(): ApiError {
  const error = new Error("The upload was cancelled");
  error.name = "AbortError";
  return createApiErrorFromFailure(error);
}

/**
 * A failed upload as an `ApiError`. The API's own address answers with problem details (its `code` decides the
 * message); a provider's answer is never read (only its status), and its address never reaches the error.
 */
function toApiError(error: Error, own: boolean): ApiError {
  const response = (error as { originalResponse?: TusResponse | null }).originalResponse;
  const status = response?.getStatus() ?? 0;
  if (status === 0) return createApiErrorFromFailure(new TypeError("Network error"));

  const problem = own ? parseProblem(response) : undefined;
  return new ApiError({
    status,
    code: problem?.code ?? (own ? `http.${status}` : CLIENT_ERROR_CODES.unknown),
    title: problem?.title ?? "The upload failed",
    detail: problem?.detail,
    traceId: problem?.traceId,
    correlationId: problem?.correlationId,
  });
}

type TusResponse = {
  getStatus(): number;
  getBody(): string;
  getHeader(header: string): string | undefined;
};

function parseProblem(
  response: TusResponse | null | undefined,
):
  | { code?: string; title?: string; detail?: string; traceId?: string; correlationId?: string }
  | undefined {
  if (!response || !(response.getHeader("Content-Type") ?? "").includes("json")) return undefined;
  try {
    const body: unknown = JSON.parse(response.getBody());
    if (typeof body !== "object" || body === null) return undefined;
    const text = (key: string) => {
      const value = (body as Record<string, unknown>)[key];
      return typeof value === "string" ? value : undefined;
    };
    return {
      code: text("code"),
      title: text("title"),
      detail: text("detail"),
      traceId: text("traceId"),
      correlationId: text("correlationId"),
    };
  } catch {
    return undefined;
  }
}
