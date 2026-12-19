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
} from "@/features/content/api";
import { formatDuration } from "@/features/content/components/video-panel";
import { contentMessageKey } from "@/features/content/labels";
import { parseItemDetail, parseVideo, parseVideoUpload } from "@/features/content/schemas";
import { AUDIT_ACTIONS } from "@/features/audit/labels";
import type { ApiClient, Uploader } from "@/lib/api/client";
import { CLIENT_ERROR_CODES, isApiError } from "@/lib/api/errors";

import bnAudit from "../../messages/bn/audit.json";
import enAudit from "../../messages/en/audit.json";
import bnContent from "../../messages/bn/content.json";
import enContent from "../../messages/en/content.json";

/** L3.1: video lessons — API layer, upload address rule, parsing and wording. */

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
  expect(["Class", "Subject", "Chapter", "Topic", "Subtopic"].filter((kind) => allowsVideo(kind as never))).toEqual([
    "Topic",
    "Subtopic",
  ]);
  expect(CONTENT_PATHS.videos).toBe("/api/v1/content/videos");
  expect(CONTENT_PATHS.videoUpload).toBe("/api/v1/content/videos/{itemId}/versions/{versionId}/upload");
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
    await expect(saveVideoDraft(client, ITEM_ID, VERSION_ID, { version: TOKEN, translations })).rejects.toBe(stop);
    expect(sent[0]).toStrictEqual({
      method: "PUT",
      path: `/api/v1/content/videos/${ITEM_ID}/versions/${VERSION_ID}`,
      body: { version: TOKEN, translations },
    });
  }
  {
    const { client, sent, stop } = recordingClient();
    await expect(reserveVideoUpload(client, ITEM_ID, VERSION_ID, TOKEN)).rejects.toBe(stop);
    expect(sent[0]).toStrictEqual({
      method: "POST",
      path: `/api/v1/content/videos/${ITEM_ID}/versions/${VERSION_ID}/upload`,
      body: { version: TOKEN },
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

test("the file goes with the session only to the API's own upload path; any other address is refused unsent", async () => {
  const uploads: { path: string; form: FormData }[] = [];
  const uploader = (async (path: string, form: FormData) => {
    uploads.push({ path, form });
    return undefined;
  }) as Uploader;
  const file = new File([new Uint8Array([1, 2, 3])], "lesson.mp4", { type: "video/mp4" });

  await uploadVideoFile(uploader, UPLOAD_URL, file);
  expect(uploads).toHaveLength(1);
  expect(uploads[0]!.path).toBe(UPLOAD_URL);
  expect((uploads[0]!.form.get("file") as File).name).toBe("lesson.mp4");

  for (const address of [
    `https://upload.example.com/${"a1".repeat(32)}`,
    `//evil.example${UPLOAD_URL}`,
    "/api/v1/content/video-uploads/fake/short",
    `/api/v1/content/items/${ITEM_ID}`,
    `${UPLOAD_URL}?next=https://evil.example`,
    `/api/v1/content/video-uploads/fake/../../me/${"a1".repeat(32)}`,
  ]) {
    expect(isApiVideoUploadUrl(address)).toBe(false);
    await expect(uploadVideoFile(uploader, address, file)).rejects.toBeInstanceOf(UnsupportedVideoUploadError);
  }
  expect(uploads).toHaveLength(1);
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
        video: video("Ready", { sizeBytes: 4096, durationSeconds: 600, readyAt: "2026-12-18T08:01:00Z", providerVideoId: "secret" }),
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

  for (const wrong of [video("Uploaded"), video("Failed", { failureCode: "Exploded" }), { ...video("Ready"), maxBytes: 0 }]) {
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
    expect(Object.keys(catalog.video.failures)).toEqual(["ProviderError", "TooLarge", "TooLong", "Missing", "NotAttached"]);
    expect(catalog.contentTypes.Video).toBeTruthy();
  }
  const actions = ["content.video_removed", "content.video_status_changed", "content.video_upload_reserved"];
  for (const action of actions) {
    expect(AUDIT_ACTIONS).toContain(action);
    for (const catalog of [enAudit, bnAudit]) {
      expect((catalog.actions as Record<string, string>)[action.replace(".", "_")]).toBeTruthy();
    }
  }
  expect(bnContent.video.heading).not.toBe(enContent.video.heading);
});
