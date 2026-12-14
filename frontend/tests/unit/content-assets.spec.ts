import { expect, test } from "@playwright/test";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { type ComponentProps, createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";

import {
  ASSET_MAX_BYTES,
  ASSET_MAX_PER_VERSION,
  assetDownloadPath,
  assetKindOfName,
  assetKindOfSignature,
  checkAssetFile,
  CONTENT_ERROR_CODES,
  CONTENT_PATHS,
  deleteAsset,
  uploadAsset,
} from "@/features/content/api";
import { formatFileSize, VersionFiles } from "@/features/content/components/version-files";
import { contentMessageKey } from "@/features/content/labels";
import {
  type ContentAsset,
  type ContentVersion,
  parseItemDetail,
} from "@/features/content/schemas";
import { formats } from "@/i18n/formats";
import {
  type ApiClient,
  createUploader,
  type RequestPolicy,
  type UploadXhr,
} from "@/lib/api/client";
import { ApiError, CLIENT_ERROR_CODES } from "@/lib/api/errors";

import bnContent from "../../messages/bn/content.json";
import enContent from "../../messages/en/content.json";

/** OB-61 part 3: the file rules mirrored in the browser, the uploader, the asset API calls, the files UI and its texts. */

const PDF = [0x25, 0x50, 0x44, 0x46, 0x2d, 0x31, 0x2e, 0x37];
const PNG = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];
const JPEG = [0xff, 0xd8, 0xff, 0xe0];
const WEBP = [0x52, 0x49, 0x46, 0x46, 1, 2, 3, 4, 0x57, 0x45, 0x42, 0x50];

const file = (bytes: number[], name: string, extra = 0) =>
  new File([new Uint8Array([...bytes, ...new Array<number>(extra).fill(7)])], name);

// ---------------------------------------------------------------- the file rules (the API stays the authority)

test("extensions and signatures name the same four kinds as the API", () => {
  expect(["a.pdf", "a.PNG", "a.jpg", "a.JPEG", "a.webp"].map(assetKindOfName)).toEqual([
    "Pdf",
    "Png",
    "Jpeg",
    "Jpeg",
    "Webp",
  ]);
  for (const name of [
    "a.svg",
    "a.gif",
    "a.html",
    "a.pdf.exe",
    "README",
    "",
    "toString",
    "a.constructor",
  ]) {
    expect(assetKindOfName(name), name).toBeUndefined();
  }
  expect(
    [PDF, PNG, JPEG, WEBP].map((bytes) => assetKindOfSignature(new Uint8Array(bytes))),
  ).toEqual(["Pdf", "Png", "Jpeg", "Webp"]);
  for (const bytes of [
    [],
    [0x25, 0x50, 0x44, 0x46],
    [0xff, 0xd8],
    [0x52, 0x49, 0x46, 0x46, 1, 2, 3, 4, 0x57, 0x41, 0x56, 0x45],
  ]) {
    expect(assetKindOfSignature(new Uint8Array(bytes))).toBeUndefined();
  }
});

test("checkAssetFile mirrors the API: limit, type, empty, 25 MB boundary, contents", async () => {
  expect(ASSET_MAX_BYTES).toBe(25 * 1024 * 1024);
  expect(ASSET_MAX_PER_VERSION).toBe(20);
  expect(await checkAssetFile(file(PDF, "notes.pdf", 100), 0)).toBeUndefined();
  expect(await checkAssetFile(file(PDF, "notes.pdf", 100), 19)).toBeUndefined();
  expect(await checkAssetFile(file(PDF, "notes.pdf", 100), 20)).toBe("limitReached");
  expect(await checkAssetFile(file(PDF, "notes.exe", 100), 0)).toBe("unsupportedType");
  expect(await checkAssetFile(file(PDF, "drawing.svg", 100), 0)).toBe("unsupportedType");
  expect(await checkAssetFile(file([], "empty.pdf"), 0)).toBe("empty");
  expect(await checkAssetFile(file(PNG, "image.pdf", 100), 0)).toBe("typeMismatch");
  expect(await checkAssetFile(file([0x3c, 0x68, 0x74], "page.png", 100), 0)).toBe("typeMismatch");

  // The size boundary without allocating 25 MB: only the first 12 bytes are ever read.
  let sliced: [number | undefined, number | undefined] | undefined;
  const sized = (size: number) => ({
    name: "big.pdf",
    size,
    slice: (start?: number, end?: number) => {
      sliced = [start, end];
      return new Blob([new Uint8Array(PDF)]);
    },
  });
  expect(await checkAssetFile(sized(ASSET_MAX_BYTES), 0)).toBeUndefined();
  expect(sliced).toEqual([0, 12]);
  expect(await checkAssetFile(sized(ASSET_MAX_BYTES + 1), 0)).toBe("tooLarge");
});

// ---------------------------------------------------------------- the uploader

type Sent = {
  method?: string;
  url?: string;
  headers: Record<string, string>;
  body?: FormData;
  credentials?: boolean;
};

/** A scripted XMLHttpRequest: each attempt answers with the next response (or a network error / abort). */
function fakeXhr(
  answers: Array<{ status: number; body?: unknown } | "network" | "hang">,
  progressOnSend?: { loaded: number; total: number },
) {
  const sent: Sent[] = [];
  const xhrs: Array<UploadXhr & { fireProgress(loaded: number, total: number): void }> = [];
  const factory = () => {
    const record: Sent = { headers: {} };
    let status = 0;
    let text = "";
    const xhr = {
      withCredentials: false,
      upload: { onprogress: null as ((event: ProgressEvent) => void) | null },
      onload: null as (() => void) | null,
      onerror: null as (() => void) | null,
      onabort: null as (() => void) | null,
      get status() {
        return status;
      },
      get responseText() {
        return text;
      },
      open(method: string, url: string) {
        record.method = method;
        record.url = url;
      },
      setRequestHeader(name: string, value: string) {
        record.headers[name.toLowerCase()] = value;
      },
      getResponseHeader: (name: string) =>
        name.toLowerCase() === "content-type" && text ? "application/problem+json" : null,
      abort() {
        xhr.onabort?.();
      },
      fireProgress(loaded: number, total: number) {
        xhr.upload.onprogress?.({ lengthComputable: true, loaded, total } as ProgressEvent);
      },
      send(body: FormData) {
        record.body = body;
        record.credentials = xhr.withCredentials;
        sent.push(record);
        if (progressOnSend) xhr.fireProgress(progressOnSend.loaded, progressOnSend.total);
        const answer = answers.shift();
        queueMicrotask(() => {
          if (answer === "network") xhr.onerror?.();
          else if (answer && answer !== "hang") {
            status = answer.status;
            text = answer.body === undefined ? "" : JSON.stringify(answer.body);
            xhr.onload?.();
          }
        });
      },
    };
    xhrs.push(xhr);
    return xhr;
  };
  return { factory, sent, xhrs };
}

const ASSET: ContentAsset = {
  id: "a1",
  versionId: "v1",
  kind: "Pdf",
  fileName: "notes.pdf",
  sizeBytes: 108,
  sha256: "0".repeat(64),
  createdBy: "u1",
  createdAt: "2026-12-06T10:00:00Z",
};

const policyWith = (overrides: Partial<RequestPolicy> = {}): RequestPolicy => ({
  headers: async () => ({ "X-CSRF-TOKEN": "csrf-1" }),
  ...overrides,
});

test("an upload is a credentialed multipart POST with the CSRF header, progress and a checked answer", async () => {
  const xhr = fakeXhr([{ status: 201, body: { ...ASSET, storageKey: "content-assets/x" } }], {
    loaded: 50,
    total: 108,
  });
  const upload = createUploader({
    baseUrl: () => "https://api.test",
    credentials: "include",
    defaultHeaders: () => ({ "Accept-Language": "bn" }),
    policy: policyWith(),
    xhr: xhr.factory,
  });
  const progress: number[] = [];
  const pending = uploadAsset(upload, "item/1", "v 1", file(PDF, "notes.pdf", 100), {
    onProgress: ({ loaded }) => progress.push(loaded),
  });

  const asset = await pending;
  expect(asset).toEqual(ASSET); // unknown fields (a storage key) never reach the interface
  const [request] = xhr.sent;
  expect(request?.method).toBe("POST");
  expect(request?.url).toBe("https://api.test/api/v1/content/items/item%2F1/versions/v%201/assets");
  expect(request?.credentials).toBe(true);
  expect(request?.headers["x-csrf-token"]).toBe("csrf-1");
  expect(request?.headers["accept-language"]).toBe("bn");
  expect(request?.headers["x-correlation-id"]).toMatch(/^[0-9a-f]{32}$/);
  expect(request?.headers["content-type"]).toBeUndefined(); // the browser sets the multipart boundary
  const sentFile = request?.body?.get("file");
  expect(sentFile).toBeInstanceOf(File);
  expect((sentFile as File).name).toBe("notes.pdf");
  expect([...(request?.body?.keys() ?? [])]).toEqual(["file"]);
  expect(progress).toEqual([50]);
});

test("a refused upload is an ApiError with the API's code; 401 retries once after a refresh, with a new token", async () => {
  const refused = fakeXhr([
    {
      status: 422,
      body: { status: 422, title: "Too many files", code: "content.asset.limit_reached" },
    },
  ]);
  const upload = createUploader({
    baseUrl: () => "https://api.test",
    policy: policyWith(),
    xhr: refused.factory,
  });
  const error = await uploadAsset(upload, "i", "v", file(PDF, "a.pdf", 10)).catch(
    (caught: unknown) => caught,
  );
  expect(error).toBeInstanceOf(ApiError);
  expect((error as ApiError).code).toBe("content.asset.limit_reached");
  expect(refused.sent).toHaveLength(1);

  let token = 0;
  const retried = fakeXhr([
    { status: 401, body: { status: 401, code: "auth.unauthenticated" } },
    { status: 201, body: ASSET },
  ]);
  const withRefresh = createUploader({
    baseUrl: () => "https://api.test",
    policy: policyWith({
      headers: async () => ({ "X-CSRF-TOKEN": `csrf-${++token}` }),
      shouldRetry: async (failure) => failure.status === 401,
    }),
    xhr: retried.factory,
  });
  expect((await uploadAsset(withRefresh, "i", "v", file(PDF, "a.pdf", 10))).id).toBe("a1");
  expect(retried.sent.map((request) => request.headers["x-csrf-token"])).toEqual([
    "csrf-1",
    "csrf-2",
  ]);
  expect(retried.sent[0]?.headers["x-correlation-id"]).toBe(
    retried.sent[1]?.headers["x-correlation-id"],
  );
});

test("a cancelled upload is client.aborted and is never retried; a network failure is a client error", async () => {
  const hanging = fakeXhr(["hang"]);
  const retry = { count: 0 };
  const upload = createUploader({
    baseUrl: () => "https://api.test",
    policy: policyWith({ shouldRetry: async () => (++retry.count, true) }),
    xhr: hanging.factory,
  });
  const controller = new AbortController();
  const pending = uploadAsset(upload, "i", "v", file(PDF, "a.pdf", 10), {
    signal: controller.signal,
  });
  await new Promise((resolve) => setTimeout(resolve, 0));
  controller.abort();
  const error = (await pending.catch((caught: unknown) => caught)) as ApiError;
  expect(error.code).toBe(CLIENT_ERROR_CODES.aborted);
  expect(retry.count).toBe(0);

  const offline = fakeXhr(["network"]);
  const failing = createUploader({ baseUrl: () => "https://api.test", xhr: offline.factory });
  const network = (await uploadAsset(failing, "i", "v", file(PDF, "a.pdf", 10)).catch(
    (caught: unknown) => caught,
  )) as ApiError;
  expect(network).toBeInstanceOf(ApiError);
  expect(network.status).toBe(0);
});

test("delete and download use the asset path; the download is a URL the browser follows, never a fetch", async () => {
  expect(CONTENT_PATHS.asset).toBe(
    "/api/v1/content/items/{itemId}/versions/{versionId}/assets/{assetId}",
  );
  const calls: string[] = [];
  const client = { delete: async (path: string) => void calls.push(path) } as unknown as Pick<
    ApiClient,
    "delete"
  >;
  await deleteAsset(client, "i", "v", "a/1");
  expect(calls).toEqual(["/api/v1/content/items/i/versions/v/assets/a%2F1"]);
  expect(assetDownloadPath("i", "v", "a")).toBe("/api/v1/content/items/i/versions/v/assets/a");
});

// ---------------------------------------------------------------- the files UI (static render)

const version = (overrides: Partial<ContentVersion> = {}): ContentVersion =>
  parseItemDetail({
    item: {
      id: "i1",
      contentType: "TextNote",
      anchorKind: "Class",
      anchorId: "c",
      classId: "c",
      status: "Active",
      isPreview: false,
      createdAt: "2026-12-06T00:00:00Z",
      version: "AAAA",
    },
    versions: [
      {
        id: "v1",
        number: 1,
        state: "Draft",
        authorId: "u1",
        createdAt: "2026-12-06T00:00:00Z",
        languages: [],
        translations: [],
        decisions: [],
        version: "AAAA",
        assets: [
          ASSET,
          {
            ...ASSET,
            id: "a2",
            kind: "Webp",
            fileName: "চিত্র.webp",
            sizeBytes: 3 * 1024 * 1024 + 300_000,
          },
        ],
        ...overrides,
      },
    ],
  }).versions[0]!;

function render(
  props: { version: ContentVersion; canManage: boolean },
  language: "en" | "bn" = "en",
) {
  const intl: ComponentProps<typeof NextIntlClientProvider> = {
    locale: language,
    messages: { content: language === "en" ? enContent : bnContent },
    timeZone: "UTC",
    formats,
    children: createElement(VersionFiles, {
      itemId: "i1",
      version: props.version,
      canManage: props.canManage,
      onDone: () => {},
      onError: () => {},
    }),
  };
  return renderToStaticMarkup(
    createElement(
      QueryClientProvider,
      { client: new QueryClient() },
      createElement(NextIntlClientProvider, intl),
    ),
  );
}

test("every viewer sees name, type, size, time and Download; only a manager sees Add and Remove", () => {
  const viewer = render({ version: version(), canManage: false });
  expect(viewer).toContain("Files (2 of 20)");
  expect(viewer).toContain("notes.pdf");
  expect(viewer).toContain("চিত্র.webp");
  expect(viewer).toContain("PDF · 1 KB");
  expect(viewer).toContain("WebP · 3.3 MB");
  expect(viewer).toMatch(/added December 6, 2026 \d{2}:\d{2}/); // local time zone
  expect(viewer).toContain('aria-label="Download notes.pdf"');
  expect(viewer).not.toContain('type="file"');
  expect(viewer).not.toContain(">Remove<");
  expect(viewer).not.toContain("content-assets");
  expect(viewer).not.toContain(ASSET.sha256);

  const manager = render({ version: version(), canManage: true });
  expect(manager).toContain('type="file"');
  expect(manager).toContain(
    'accept=".pdf,.png,.jpg,.jpeg,.webp,application/pdf,image/png,image/jpeg,image/webp"',
  );
  expect(manager.match(/>Remove</g)).toHaveLength(2);
  expect(manager).toContain("up to 25 MB each; at most 20 files per version");
});

test("empty and full versions explain themselves; a full version disables Add", () => {
  expect(render({ version: version({ assets: [] }), canManage: true })).toContain("No files yet.");
  const assets = Array.from({ length: 20 }, (_, index) => ({ ...ASSET, id: `a${index}` }));
  const full = render({ version: version({ assets }), canManage: true });
  expect(full).toContain("Files (20 of 20)");
  expect(full).toContain("This version has the maximum number of files.");
  expect(full).toMatch(/<input[^>]*type="file"[^>]*disabled=""/);
});

test("Bangla: texts in Bangla, digits Western", () => {
  const bangla = render({ version: version(), canManage: true }, "bn");
  expect(bangla).toContain("ফাইল (20টির মধ্যে 2টি)");
  expect(bangla).toContain("ডাউনলোড");
  expect(bangla).toContain("সরান");
  expect(bangla).toContain("ফাইল যোগ করুন");
  expect(bangla).not.toMatch(/[০-৯]/);
  const t = (key: string, values: { size: string }) =>
    `${values.size} ${key.endsWith("Kb") ? "KB" : "MB"}`;
  expect(formatFileSize(512, "bn", t)).toBe("1 KB");
  expect(formatFileSize(25 * 1024 * 1024, "bn", t)).toBe("25 MB");
});

// ---------------------------------------------------------------- texts

test("every file text and every asset error code exist in both languages, Bangla in Bangla script", () => {
  const keys = (value: unknown, prefix = ""): string[] =>
    typeof value === "object" && value !== null
      ? Object.entries(value).flatMap(([key, inner]) =>
          keys(inner, prefix ? `${prefix}.${key}` : key),
        )
      : [prefix];
  expect(keys(bnContent.files).sort()).toEqual(keys(enContent.files).sort());
  for (const code of CONTENT_ERROR_CODES.filter((entry) => entry.startsWith("content.asset."))) {
    for (const catalog of [enContent, bnContent]) {
      expect(
        (catalog.errors as Record<string, string>)[contentMessageKey(code)],
        code,
      ).toBeTruthy();
    }
    expect((bnContent.errors as Record<string, string>)[contentMessageKey(code)]).toMatch(/[ঀ-৿]/);
  }
  for (const [key, value] of Object.entries(bnContent.files)) {
    if (typeof value === "string" && !["sizeKb", "sizeMb"].includes(key))
      expect(value, key).toMatch(/[ঀ-৿]/);
  }
  for (const value of Object.values(bnContent.files.problems)) expect(value).not.toMatch(/[০-৯]/);
});
