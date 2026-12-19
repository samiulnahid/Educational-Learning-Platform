import { getPublicEnv } from "@/config/env";
import {
  ApiError,
  CLIENT_ERROR_CODES,
  createApiErrorFromFailure,
  createApiErrorFromResponse,
  isApiError,
} from "@/lib/api/errors";
import { createBrowserAuth } from "@/lib/auth/browser-auth";

/**
 * Fetch-based API client shared by the browser and server entry points.
 *
 * - Browser code uses `apiClient` from this module (public base URL, cookies included).
 * - Server Components use `serverApiClient` from `@/lib/api/server` (internal base URL).
 * - Components never call `fetch` against the API directly.
 *
 * Authentication (S1.7a): the API sets HttpOnly cookies, which `credentials: "include"` sends
 * automatically; tokens are never stored in localStorage or read by JavaScript. The browser client
 * adds the anti-forgery header and refreshes the session on `401` through its request policy
 * (`@/lib/auth/browser-auth`); a request is sent at most twice.
 */

export const CORRELATION_ID_HEADER = "X-Correlation-Id";

export type HttpMethod = "GET" | "POST" | "PUT" | "PATCH" | "DELETE";

export type QueryValue = string | number | boolean | null | undefined;

export type ApiRequestOptions = {
  method?: HttpMethod;
  /** Serialised as JSON. Use `FormData` for multipart uploads. */
  body?: unknown;
  query?: Record<string, QueryValue | readonly QueryValue[]>;
  headers?: HeadersInit;
  signal?: AbortSignal;
  /** Next.js fetch cache options, for Server Component calls. */
  cache?: RequestCache;
  next?: NextFetchRequestConfig;
};

/** What a request policy sees of a request: the method and the path without query string. */
export type PolicyRequest = {
  readonly method: HttpMethod;
  /** Always starts with "/", e.g. `/api/v1/me`. */
  readonly path: string;
};

/**
 * Per-request hooks (the browser client uses them for CSRF and session refresh). The client sends a
 * request at most twice: `shouldRetry` is consulted once, and the second attempt's failure is thrown.
 */
export type RequestPolicy = {
  /** Headers for one attempt; called before each attempt, so a retry can carry a new token. */
  headers?(request: PolicyRequest): Promise<HeadersInit | undefined>;
  /** Called after a successful (2xx) response. */
  succeeded?(request: PolicyRequest): void;
  /** Whether a failed first attempt should be sent once more. */
  shouldRetry?(error: ApiError, request: PolicyRequest): Promise<boolean>;
};

export type ApiClientOptions = {
  /** Resolved lazily so environment validation only runs when the API is actually called. */
  baseUrl: () => string;
  credentials?: RequestCredentials;
  /** Extra headers added to every request (for example forwarded auth headers on the server). */
  defaultHeaders?: () => HeadersInit | Promise<HeadersInit>;
  policy?: RequestPolicy;
  /** The fetch implementation; tests inject one. Defaults to the global `fetch`. */
  fetch?: typeof fetch;
};

export type ApiClient = {
  request<T>(path: string, options?: ApiRequestOptions): Promise<T>;
  get<T>(path: string, options?: Omit<ApiRequestOptions, "method" | "body">): Promise<T>;
  post<T>(
    path: string,
    body?: unknown,
    options?: Omit<ApiRequestOptions, "method" | "body">,
  ): Promise<T>;
  put<T>(
    path: string,
    body?: unknown,
    options?: Omit<ApiRequestOptions, "method" | "body">,
  ): Promise<T>;
  patch<T>(
    path: string,
    body?: unknown,
    options?: Omit<ApiRequestOptions, "method" | "body">,
  ): Promise<T>;
  delete<T>(path: string, options?: Omit<ApiRequestOptions, "method" | "body">): Promise<T>;
};

export function createApiClient(clientOptions: ApiClientOptions): ApiClient {
  async function request<T>(path: string, options: ApiRequestOptions = {}): Promise<T> {
    const { method = "GET", body, query, signal, cache, next } = options;
    const { policy } = clientOptions;
    const policyRequest: PolicyRequest = { method, path: policyPath(path) };

    const headers = new Headers(await clientOptions.defaultHeaders?.());
    new Headers(options.headers).forEach((value, key) => headers.set(key, value));
    headers.set("Accept", "application/json, application/problem+json");

    // One correlation id for the logical request, including its retry.
    const correlationId = headers.get(CORRELATION_ID_HEADER) ?? createCorrelationId();
    headers.set(CORRELATION_ID_HEADER, correlationId);

    let requestBody: BodyInit | undefined;
    if (body instanceof FormData) {
      requestBody = body;
    } else if (body !== undefined) {
      headers.set("Content-Type", "application/json");
      requestBody = JSON.stringify(body);
    }

    const url = buildUrl(clientOptions.baseUrl(), path, query);
    const fetchImpl = clientOptions.fetch ?? fetch;

    async function send(): Promise<T> {
      const attemptHeaders = new Headers(headers);
      new Headers(await policy?.headers?.(policyRequest)).forEach((value, key) =>
        attemptHeaders.set(key, value),
      );

      let response: Response;
      try {
        response = await fetchImpl(url, {
          method,
          headers: attemptHeaders,
          body: requestBody,
          signal,
          cache,
          next,
          credentials: clientOptions.credentials,
        });
      } catch (error) {
        throw createApiErrorFromFailure(error, correlationId);
      }

      const responseBody = await readBody(response, correlationId);
      if (!response.ok) {
        throw createApiErrorFromResponse(response, responseBody, correlationId);
      }
      policy?.succeeded?.(policyRequest);
      return responseBody as T;
    }

    try {
      return await send();
    } catch (error) {
      if (!policy?.shouldRetry || !isApiError(error) || signal?.aborted) throw error;
      if (!(await policy.shouldRetry(error, policyRequest))) throw error;
    }
    // The single retry: whatever happens now is final.
    return send();
  }

  return {
    request,
    get: (path, options) => request(path, { ...options, method: "GET" }),
    post: (path, body, options) => request(path, { ...options, method: "POST", body }),
    put: (path, body, options) => request(path, { ...options, method: "PUT", body }),
    patch: (path, body, options) => request(path, { ...options, method: "PATCH", body }),
    delete: (path, options) => request(path, { ...options, method: "DELETE" }),
  };
}

const browserClientOptions: ApiClientOptions = {
  baseUrl: () => getPublicEnv().NEXT_PUBLIC_API_BASE_URL,
  credentials: "include",
  defaultHeaders: (): HeadersInit => {
    const language = typeof document === "undefined" ? "" : document.documentElement.lang;
    return language ? { "Accept-Language": language } : {};
  },
};

/**
 * CSRF token and session refresh of this browser tab. Their own calls use a client without the
 * auth policy, so they can never recurse. `browserAuth.session.refresh()` is the silent refresh.
 */
export const browserAuth = createBrowserAuth({
  client: createApiClient(browserClientOptions),
  locks: () => (typeof navigator === "undefined" ? undefined : navigator.locks),
});

/**
 * Client for browser code: public API URL, with cookies sent cross-origin. `Accept-Language` is
 * the language of the page (`<html lang>`), so API messages match the interface. State-changing
 * requests carry the anti-forgery token; a `401` outside `/api/v1/auth/` refreshes the session once.
 */
export const apiClient = createApiClient({ ...browserClientOptions, policy: browserAuth.policy });

/** Upload progress: bytes sent so far of the whole request body. */
export type UploadProgress = { loaded: number; total: number };

/** The part of `XMLHttpRequest` an upload uses (tests inject a fake). */
export type UploadXhr = {
  open(method: string, url: string): void;
  setRequestHeader(name: string, value: string): void;
  getResponseHeader(name: string): string | null;
  send(body: FormData): void;
  abort(): void;
  withCredentials: boolean;
  readonly status: number;
  readonly responseText: string;
  readonly upload: { onprogress: ((event: ProgressEvent) => void) | null };
  onload: (() => void) | null;
  onerror: (() => void) | null;
  onabort: (() => void) | null;
};

export type Uploader = <T>(
  path: string,
  form: FormData,
  options?: { onProgress?: (progress: UploadProgress) => void; signal?: AbortSignal },
) => Promise<T>;

/**
 * A multipart `POST` with upload progress (OB-61). `fetch` cannot report upload progress, so this uses
 * `XMLHttpRequest`, with exactly the client's rules: the same base URL, cookies, default headers, correlation id and
 * request policy (the anti-forgery header, one retry after a refreshed session or a renewed CSRF token), and the same
 * error handling (`ApiError`, problem details). The body is the browser's `FormData`, streamed by the browser; it is
 * never read into memory here.
 */
export function createUploader(
  clientOptions: ApiClientOptions & { xhr?: () => UploadXhr },
): Uploader {
  return async function upload<T>(
    path: string,
    form: FormData,
    options: { onProgress?: (progress: UploadProgress) => void; signal?: AbortSignal } = {},
  ): Promise<T> {
    const { policy } = clientOptions;
    const policyRequest: PolicyRequest = { method: "POST", path: policyPath(path) };
    const url = buildUrl(clientOptions.baseUrl(), path);
    const correlationId = createCorrelationId();
    const { signal, onProgress } = options;

    async function send(): Promise<T> {
      const headers = new Headers(await clientOptions.defaultHeaders?.());
      headers.set("Accept", "application/json, application/problem+json");
      headers.set(CORRELATION_ID_HEADER, correlationId);
      new Headers(await policy?.headers?.(policyRequest)).forEach((value, key) =>
        headers.set(key, value),
      );

      const answer = await new Promise<{
        status: number;
        text: string;
        contentType: string | null;
      }>((resolve, reject) => {
        if (signal?.aborted) {
          reject(createApiErrorFromFailure(abortError(), correlationId));
          return;
        }
        const xhr = clientOptions.xhr?.() ?? (new XMLHttpRequest() as unknown as UploadXhr);
        xhr.open("POST", url);
        xhr.withCredentials = clientOptions.credentials === "include";
        headers.forEach((value, key) => xhr.setRequestHeader(key, value));
        xhr.upload.onprogress = (event) => {
          if (event.lengthComputable) onProgress?.({ loaded: event.loaded, total: event.total });
        };
        const onAbort = () => xhr.abort();
        signal?.addEventListener("abort", onAbort, { once: true });
        const done = () => signal?.removeEventListener("abort", onAbort);
        xhr.onload = () => {
          done();
          resolve({
            status: xhr.status,
            text: xhr.responseText,
            contentType: xhr.getResponseHeader("Content-Type"),
          });
        };
        xhr.onerror = () => {
          done();
          reject(createApiErrorFromFailure(new TypeError("Network error"), correlationId));
        };
        xhr.onabort = () => {
          done();
          reject(createApiErrorFromFailure(abortError(), correlationId));
        };
        xhr.send(form);
      });

      const empty = answer.status === 204 || answer.status === 205;
      const response = new Response(empty ? null : answer.text, {
        status: answer.status,
        headers: answer.contentType ? { "Content-Type": answer.contentType } : {},
      });
      const body = await readBody(response, correlationId);
      if (!response.ok) {
        throw createApiErrorFromResponse(response, body, correlationId);
      }
      policy?.succeeded?.(policyRequest);
      return body as T;
    }

    try {
      return await send();
    } catch (error) {
      if (!policy?.shouldRetry || !isApiError(error) || signal?.aborted) throw error;
      if (!(await policy.shouldRetry(error, policyRequest))) throw error;
    }
    return send();
  };
}

/** Uploads from the browser: the same options and policy as {@link apiClient}. */
export const apiUploader: Uploader = createUploader({
  ...browserClientOptions,
  policy: browserAuth.policy,
});

/** The absolute API URL of a path (for links the browser follows itself, such as file downloads). */
export function apiUrl(path: string): string {
  return buildUrl(browserClientOptions.baseUrl(), path);
}

/**
 * L3.2a: what a resumable (tus) upload to the API's own address needs from this browser session, with the client's
 * rules: the absolute URL, the page language, a correlation id and the anti-forgery token (a `PATCH` changes state),
 * and whether a failed attempt may be sent once more (after a refreshed session or a renewed CSRF token). Used only
 * for the API's own path; a video provider's address never receives them.
 */
export type ApiUploadSession = {
  url(path: string): string;
  headers(path: string): Promise<Record<string, string>>;
  shouldRetry(error: ApiError, path: string): Promise<boolean>;
};

export const apiUploadSession: ApiUploadSession = {
  url: apiUrl,
  async headers(path) {
    const headers = new Headers(await browserClientOptions.defaultHeaders?.());
    headers.set(CORRELATION_ID_HEADER, createCorrelationId());
    new Headers(
      await browserAuth.policy.headers?.({ method: "PATCH", path: policyPath(path) }),
    ).forEach((value, key) => headers.set(key, value));
    return Object.fromEntries(headers.entries());
  },
  async shouldRetry(error, path) {
    return (
      (await browserAuth.policy.shouldRetry?.(error, {
        method: "PATCH",
        path: policyPath(path),
      })) ?? false
    );
  },
};

function abortError(): Error {
  const error = new Error("The upload was cancelled");
  error.name = "AbortError";
  return error;
}

export function buildUrl(
  baseUrl: string,
  path: string,
  query?: ApiRequestOptions["query"],
): string {
  const url = new URL(path.replace(/^\/+/, ""), baseUrl.endsWith("/") ? baseUrl : `${baseUrl}/`);
  for (const [key, raw] of Object.entries(query ?? {})) {
    const values = Array.isArray(raw) ? raw : [raw];
    for (const value of values) {
      if (value !== undefined && value !== null) {
        url.searchParams.append(key, String(value));
      }
    }
  }
  return url.toString();
}

/** The request path as policies see it: leading "/", no query string or fragment. */
function policyPath(path: string): string {
  return `/${path.replace(/^\/+/, "").split(/[?#]/, 1)[0] ?? ""}`;
}

async function readBody(response: Response, correlationId: string): Promise<unknown> {
  if (response.status === 204 || response.status === 205) {
    return undefined;
  }
  const text = await response.text();
  if (text.length === 0) {
    return undefined;
  }
  const contentType = response.headers.get("Content-Type") ?? "";
  if (!contentType.includes("json")) {
    return text;
  }
  try {
    return JSON.parse(text) as unknown;
  } catch (error) {
    throw new ApiError({
      status: response.status,
      code: CLIENT_ERROR_CODES.invalidResponse,
      title: "The server returned an invalid response",
      correlationId,
      cause: error,
    });
  }
}

function createCorrelationId(): string {
  return globalThis.crypto.randomUUID().replaceAll("-", "");
}
