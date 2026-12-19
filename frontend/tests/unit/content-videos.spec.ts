import { expect, test } from "@playwright/test";

import {
  allowsVideo,
  CONTENT_ERROR_CODES,
  CONTENT_PATHS,
  CONTENT_TYPES,
  createVideo,
  isApiVideoUploadUrl,
  previewVideo,
  refreshVideo,
  removeVideo,
  reserveVideoUpload,
  saveVideoDraft,
  UnsupportedVideoUploadError,
  uploadVideoFile,
  videoUploadTarget,
} from "@/features/content/api";
import { formatDuration } from "@/features/content/components/video-panel";
import { contentMessageKey } from "@/features/content/labels";
import { parseItemDetail, parseVideo, parseVideoUpload } from "@/features/content/schemas";
import {
  createVideoUploader,
  VIDEO_UPLOAD_CHUNK_BYTES,
  type TusUploadFactory,
  type VideoUploader,
  type VideoUploadTarget,
} from "@/features/content/video-upload";
import { AUDIT_ACTIONS } from "@/features/audit/labels";
import type { ApiClient, ApiUploadSession } from "@/lib/api/client";
import { ApiError, CLIENT_ERROR_CODES, isApiError } from "@/lib/api/errors";

import bnAudit from "../../messages/bn/audit.json";
import enAudit from "../../messages/en/audit.json";
import bnContent from "../../messages/bn/content.json";
import enContent from "../../messages/en/content.json";

/** L3.1 and L3.2a: video lessons — API layer, upload address rule, the resumable upload, parsing and wording. */

const ITEM_ID = "11111111-1111-7111-8111-111111111111";
const VERSION_ID = "22222222-2222-7222-8222-222222222222";
const VIDEO_ID = "33333333-3333-7333-8333-333333333333";
const TOKEN = "42";
const UPLOAD_URL = `/api/v1/content/video-uploads/fake/${"a1".repeat(32)}`;

const video = (status: string, extra: Record<string, unknown> = {}) => ({
  id: VIDEO_ID,
  status,
  failureCode: null,
  maxBytes: 2147483648,
  maxDurationSeconds: 3600,
  sizeBytes: null,
  durationSeconds: null,
  uploadExpiresAt: null,
  statusChangedAt: "2026-12-18T08:00:00Z",
  readyAt: null,
  ...extra,
});

/** Records the one request a call sends, then stops it. */
function recordingClient() {
  const sent: { method: string; path: string; body: unknown }[] = [];
  const stop = new Error("recorded");
  const record = (method: string) => async (path: string, body?: unknown) => {
    sent.push({ method, path, body });
    throw stop;
  };
  const client = {
    get: record("GET"),
    post: record("POST"),
    put: record("PUT"),
    delete: record("DELETE"),
  } as unknown as ApiClient;
  return { client, sent, stop };
}

test("Video is a content type, only on topics and subtopics, with its own endpoints", () => {
  expect(CONTENT_TYPES).toContain("Video");
  expect(
    ["Class", "Subject", "Chapter", "Topic", "Subtopic"].filter((kind) =>
      allowsVideo(kind as never),
    ),
  ).toEqual(["Topic", "Subtopic"]);
  expect(CONTENT_PATHS.videos).toBe("/api/v1/content/videos");
  expect(CONTENT_PATHS.videoUpload).toBe(
    "/api/v1/content/videos/{itemId}/versions/{versionId}/upload",
  );
});

test("create, save and reserve send exactly the request contracts' fields", async () => {
  const translations = [{ languageCode: "bn", title: "শিরোনাম", body: "বিবরণ" }];
  {
    const { client, sent, stop } = recordingClient();
    await expect(
      createVideo(client, {
        anchorKind: "Topic",
        anchorId: ITEM_ID,
        translations: [{ ...translations[0]!, extra: "dropped" } as never],
      }),
    ).rejects.toBe(stop);
    expect(sent[0]).toStrictEqual({
      method: "POST",
      path: "/api/v1/content/videos",
      body: { anchorKind: "Topic", anchorId: ITEM_ID, translations },
    });
  }
  {
    const { client, sent, stop } = recordingClient();
    await expect(
      saveVideoDraft(client, ITEM_ID, VERSION_ID, { version: TOKEN, translations }),
    ).rejects.toBe(stop);
    expect(sent[0]).toStrictEqual({
      method: "PUT",
      path: `/api/v1/content/videos/${ITEM_ID}/versions/${VERSION_ID}`,
      body: { version: TOKEN, translations },
    });
  }
  {
    const { client, sent, stop } = recordingClient();
    await expect(reserveVideoUpload(client, ITEM_ID, VERSION_ID, TOKEN, 123_456_789)).rejects.toBe(
      stop,
    );
    expect(sent[0]).toStrictEqual({
      method: "POST",
      path: `/api/v1/content/videos/${ITEM_ID}/versions/${VERSION_ID}/upload`,
      body: { version: TOKEN, sizeBytes: 123_456_789 },
    });
  }
});

test("refresh, preview and remove use the version's video paths", async () => {
  for (const [call, method, suffix] of [
    [refreshVideo, "POST", "refresh"],
    [previewVideo, "POST", "preview"],
    [removeVideo, "DELETE", "video"],
  ] as const) {
    const { client, sent, stop } = recordingClient();
    await expect(call(client, ITEM_ID, VERSION_ID)).rejects.toBe(stop);
    expect(sent[0]).toMatchObject({
      method,
      path: `/api/v1/content/videos/${ITEM_ID}/versions/${VERSION_ID}/${suffix}`,
    });
  }
});

test("the session goes only to the API's own upload path, a provider gets only an https address; anything else is refused unsent", async () => {
  const sent: VideoUploadTarget[] = [];
  const uploader: VideoUploader = async (target) => {
    sent.push(target);
  };
  const file = new File([new Uint8Array([1, 2, 3])], "lesson.mp4", { type: "video/mp4" });
  const provider = "https://upload.provider.example/tus/abc123?tusv2=true";

  await uploadVideoFile(uploader, UPLOAD_URL, file);
  await uploadVideoFile(uploader, provider, file);
  expect(sent).toStrictEqual([
    { kind: "api", path: UPLOAD_URL },
    { kind: "provider", url: provider },
  ]);
  expect(isApiVideoUploadUrl(provider)).toBe(false);

  for (const address of [
    `http://upload.example.com/${"a1".repeat(32)}`,
    `//evil.example${UPLOAD_URL}`,
    "/api/v1/content/video-uploads/fake/short",
    `/api/v1/content/items/${ITEM_ID}`,
    `${UPLOAD_URL}?next=https://evil.example`,
    `/api/v1/content/video-uploads/fake/../../me/${"a1".repeat(32)}`,
    "https://user:secret@upload.example.com/tus/x",
    "https://upload.example.com/tus/x#fragment",
    "javascript:alert(1)",
    "https://",
    "",
  ]) {
    expect(videoUploadTarget(address)).toBeUndefined();
    await expect(uploadVideoFile(uploader, address, file)).rejects.toBeInstanceOf(
      UnsupportedVideoUploadError,
    );
  }
  expect(sent).toHaveLength(2);
});

/** A fake tus Upload: records its options; the test decides how it ends. */
function fakeTus() {
  const uploads: {
    file: File;
    options: Parameters<TusUploadFactory>[1];
    started: boolean;
    aborted: boolean;
  }[] = [];
  const tus: TusUploadFactory = (file, options) => {
    const entry = { file, options, started: false, aborted: false };
    uploads.push(entry);
    return {
      start: () => {
        entry.started = true;
      },
      abort: async () => {
        entry.aborted = true;
      },
    };
  };
  return { tus, uploads };
}

function fakeSession(retries: boolean[] = []): ApiUploadSession & { asked: string[] } {
  const asked: string[] = [];
  let token = 0;
  return {
    asked,
    url: (path) => `https://api.example.test${path}`,
    headers: async (path) => {
      asked.push(path);
      token += 1;
      return { "Accept-Language": "bn", "X-CSRF-TOKEN": `csrf-${token}` };
    },
    shouldRetry: async () => retries.shift() ?? false,
  };
}

const failure = (status: number, body = "", contentType = "application/problem+json") =>
  Object.assign(new Error("tus: unexpected response"), {
    originalResponse: {
      getStatus: () => status,
      getBody: () => body,
      getHeader: (name: string) =>
        name.toLowerCase() === "content-type" ? contentType : undefined,
    },
  });

const settle = () => new Promise((resolve) => setTimeout(resolve, 0));

test("the API's own address: tus with 50 MiB chunks, the session's headers and cookies, never a stored address", async () => {
  const { tus, uploads } = fakeTus();
  const session = fakeSession();
  const progress: unknown[] = [];
  const file = new File([new Uint8Array(10)], "lesson.mp4");

  const done = createVideoUploader({ session, tus })({ kind: "api", path: UPLOAD_URL }, file, {
    onProgress: (value) => progress.push(value),
  });
  await settle();
  const upload = uploads[0]!;
  expect(upload.started).toBe(true);
  expect(upload.file).toBe(file);
  expect(upload.options).toMatchObject({
    uploadUrl: `https://api.example.test${UPLOAD_URL}`,
    chunkSize: VIDEO_UPLOAD_CHUNK_BYTES,
    storeFingerprintForResuming: false,
    removeFingerprintOnSuccess: false,
    headers: { "Accept-Language": "bn", "X-CSRF-TOKEN": "csrf-1" },
  });
  expect(VIDEO_UPLOAD_CHUNK_BYTES).toBe(52_428_800);
  expect(VIDEO_UPLOAD_CHUNK_BYTES % 262_144).toBe(0);
  expect(upload.options.endpoint).toBeUndefined(); // never creates an upload: the address was reserved
  expect(upload.options.metadata).toBeUndefined();

  const xhr = { withCredentials: false };
  await upload.options.onBeforeRequest!({ getUnderlyingObject: () => xhr } as never);
  expect(xhr.withCredentials).toBe(true);

  upload.options.onProgress!(5, 10);
  upload.options.onSuccess!({} as never);
  await done;
  expect(progress).toStrictEqual([{ loaded: 5, total: 10 }]);
});

test("a provider's address gets no cookie and no header of ours, and its answer never reaches the error", async () => {
  const { tus, uploads } = fakeTus();
  const session = fakeSession([true]);
  const address = "https://upload.provider.example/tus/abc123?tusv2=true";

  const done = createVideoUploader({ session, tus })(
    { kind: "provider", url: address },
    new File([], "a.mp4"),
  );
  await settle();
  const upload = uploads[0]!;
  expect(upload.options.uploadUrl).toBe(address);
  expect(upload.options.headers).toStrictEqual({});
  expect(session.asked).toStrictEqual([]);
  const xhr = { withCredentials: true };
  await upload.options.onBeforeRequest!({ getUnderlyingObject: () => xhr } as never);
  expect(xhr.withCredentials).toBe(false);

  upload.options.onError!(
    failure(403, JSON.stringify({ code: "secret.code", title: address }), "application/json"),
  );
  const error = await done.catch((value: unknown) => value);
  expect(error).toBeInstanceOf(ApiError);
  expect(error).toMatchObject({
    status: 403,
    code: CLIENT_ERROR_CODES.unknown,
    title: "The upload failed",
  });
  expect(JSON.stringify(error)).not.toContain("abc123");
  expect(uploads).toHaveLength(1); // a provider's failure is never retried with the session
});

test("the API's problem code decides the message; a network failure is client.network_error", async () => {
  for (const [error, code, status] of [
    [
      failure(
        409,
        JSON.stringify({
          code: "content.video.upload_offset_mismatch",
          title: "Upload out of step",
        }),
      ),
      "content.video.upload_offset_mismatch",
      409,
    ],
    [
      failure(404, JSON.stringify({ code: "content.video.not_found", title: "Not found" })),
      "content.video.not_found",
      404,
    ],
    [failure(500, "<html>", "text/html"), "http.500", 500],
    [new Error("tus: failed to upload chunk"), CLIENT_ERROR_CODES.network, 0],
  ] as const) {
    const { tus, uploads } = fakeTus();
    const done = createVideoUploader({ session: fakeSession(), tus })(
      { kind: "api", path: UPLOAD_URL },
      new File([], "a.mp4"),
    );
    await settle();
    uploads[0]!.options.onError!(error);
    await expect(done).rejects.toMatchObject({ code, status });
  }
});

test("after a refreshed session or a renewed CSRF token the API's address is tried once more, resuming", async () => {
  const { tus, uploads } = fakeTus();
  const session = fakeSession([true, true]);
  const done = createVideoUploader({ session, tus })(
    { kind: "api", path: UPLOAD_URL },
    new File([], "a.mp4"),
  );
  await settle();
  uploads[0]!.options.onError!(
    failure(403, JSON.stringify({ code: "auth.csrf_invalid", title: "Forbidden" })),
  );
  await settle();
  expect(uploads).toHaveLength(2);
  expect(uploads[1]!.options).toMatchObject({
    uploadUrl: uploads[0]!.options.uploadUrl,
    headers: { "X-CSRF-TOKEN": "csrf-2" },
  });

  // Only once: a second failure is final.
  uploads[1]!.options.onError!(
    failure(401, JSON.stringify({ code: "auth.unauthorized", title: "Unauthorized" })),
  );
  await expect(done).rejects.toMatchObject({ code: "auth.unauthorized" });
  expect(uploads).toHaveLength(2);
});

test("cancelling aborts the upload (without terminating the reserved address) and reports client.aborted", async () => {
  const { tus, uploads } = fakeTus();
  const controller = new AbortController();
  const done = createVideoUploader({ session: fakeSession([true]), tus })(
    { kind: "api", path: UPLOAD_URL },
    new File([], "a.mp4"),
    {
      signal: controller.signal,
    },
  );
  await settle();
  controller.abort();
  await expect(done).rejects.toMatchObject({ code: CLIENT_ERROR_CODES.aborted });
  expect(uploads).toHaveLength(1);
  expect(uploads[0]!.aborted).toBe(true);

  // Already cancelled: nothing is started.
  const before = uploads.length;
  await expect(
    createVideoUploader({ session: fakeSession(), tus })(
      { kind: "api", path: UPLOAD_URL },
      new File([], "a.mp4"),
      {
        signal: controller.signal,
      },
    ),
  ).rejects.toMatchObject({ code: CLIENT_ERROR_CODES.aborted });
  expect(uploads).toHaveLength(before);
});

test("a version's video is parsed; the provider's id is never kept; an unknown status is refused", () => {
  const detail = parseItemDetail({
    item: {
      id: ITEM_ID,
      contentType: "Video",
      anchorKind: "Topic",
      anchorId: ITEM_ID,
      classId: ITEM_ID,
      status: "Active",
      publishedVersionId: null,
      isPreview: false,
      title: "T",
      titleLanguage: "bn",
      createdAt: "2026-12-18T08:00:00Z",
      version: "1",
      kind: null,
      sortOrder: 1,
    },
    versions: [
      {
        id: VERSION_ID,
        number: 1,
        state: "Draft",
        authorId: ITEM_ID,
        createdAt: "2026-12-18T08:00:00Z",
        languages: ["bn"],
        translations: [{ languageCode: "bn", title: "T", body: "D" }],
        decisions: [],
        version: TOKEN,
        kind: null,
        assets: [],
        video: video("Ready", {
          sizeBytes: 4096,
          durationSeconds: 600,
          readyAt: "2026-12-18T08:01:00Z",
          providerVideoId: "secret",
        }),
      },
    ],
  });
  const parsed = detail.versions[0]!.video!;
  expect(parsed.status).toBe("Ready");
  expect(Object.keys(parsed)).not.toContain("providerVideoId");

  const upload = parseVideoUpload({
    video: video("AwaitingUpload", { uploadExpiresAt: "2026-12-18T08:30:00Z" }),
    uploadUrl: UPLOAD_URL,
    uploadExpiresAt: "2026-12-18T08:30:00Z",
  });
  expect(upload.uploadUrl).toBe(UPLOAD_URL);

  for (const wrong of [
    video("Uploaded"),
    video("Failed", { failureCode: "Exploded" }),
    { ...video("Ready"), maxBytes: 0 },
  ]) {
    let failure: unknown;
    try {
      parseVideo(wrong);
    } catch (error) {
      failure = error;
    }
    expect(isApiError(failure) && failure.code === CLIENT_ERROR_CODES.invalidResponse).toBe(true);
  }
});

test("durations read as minutes and seconds (hours when needed), Western digits in both languages", () => {
  expect(formatDuration(600, "en")).toBe("10:00");
  expect(formatDuration(65, "bn")).toBe("1:05");
  expect(formatDuration(3723, "bn")).toBe("1:02:03");
});

test("every video error code, status, failure and audit action has Bangla and English text", () => {
  const codes = CONTENT_ERROR_CODES.filter((code) => code.startsWith("content.video."));
  expect(codes).toEqual([
    "content.video.anchor_not_allowed",
    "content.video.not_found",
    "content.video.not_ready",
    "content.video.upload_in_progress",
    "content.video.provider_unavailable",
    "content.video.too_large",
    "content.video.upload_offset_mismatch",
    "content.video.invalid_upload_chunk",
  ]);
  for (const catalog of [enContent, bnContent]) {
    const errors = catalog.errors as Record<string, string>;
    for (const code of codes) expect(errors[contentMessageKey(code)]).toBeTruthy();
    expect(Object.keys(catalog.video.statuses)).toEqual([
      "Reserved",
      "AwaitingUpload",
      "Processing",
      "Ready",
      "Failed",
      "Abandoned",
    ]);
    expect(Object.keys(catalog.video.failures)).toEqual([
      "ProviderError",
      "TooLarge",
      "TooLong",
      "Missing",
      "NotAttached",
    ]);
    expect(catalog.contentTypes.Video).toBeTruthy();
  }
  const actions = [
    "content.video_removed",
    "content.video_status_changed",
    "content.video_upload_reserved",
  ];
  for (const action of actions) {
    expect(AUDIT_ACTIONS).toContain(action);
    for (const catalog of [enAudit, bnAudit]) {
      expect((catalog.actions as Record<string, string>)[action.replace(".", "_")]).toBeTruthy();
    }
  }
  expect(bnContent.video.heading).not.toBe(enContent.video.heading);
});
