import type { ApiClient, Uploader, UploadProgress } from "@/lib/api/client";
import type { paths } from "@/lib/api/schema";
import {
  type ContentAsset,
  type ContentItemDetail,
  type ContentVideo,
  type ContentVideoPreview,
  type ContentVideoUpload,
  type ContentItemPage,
  type ContentVersion,
  type LessonOrder,
  parseLessonOrder,
  parseAsset,
  parseItemDetail,
  parseDuplicates,
  parseItemPage,
  parseVersion,
  parseVideo,
  parseVideoPreview,
  parseVideoUpload,
  type QuestionDuplicate,
} from "@/features/content/schemas";
import type {
  VideoUploader,
  VideoUploadOptions,
  VideoUploadTarget,
} from "@/features/content/video-upload";

/**
 * The content governance API (C0; docs/api/README.md, content-governance.md). Admin only. Writing needs
 * `content.author`, reviewing `content.review`, withdrawing and archiving items `content.withdraw`; reads
 * need any of the three. The API decides every request (and the class scope: an item outside it is
 * answered like a missing one), never this code. Every answer is checked at runtime: anything else is
 * `client.invalid_response`. Writes carry the opaque `version` token of the item or version they change.
 */

export const ANCHOR_KINDS = ["Class", "Subject", "Chapter", "Topic", "Subtopic"] as const;
export type AnchorKind = (typeof ANCHOR_KINDS)[number];

export const VERSION_STATES = [
  "Draft",
  "Submitted",
  "Retracted",
  "RevisionRequested",
  "Published",
  "Superseded",
  "Withdrawn",
  "Archived",
] as const;
export type VersionState = (typeof VERSION_STATES)[number];

export const WITHDRAWAL_CATEGORIES = [
  "FactualError",
  "Inappropriate",
  "Copyright",
  "Other",
] as const;
export type WithdrawalCategory = (typeof WITHDRAWAL_CATEGORIES)[number];

export const CONTENT_PAGE_SIZE = 20;

/** The content error codes the interface explains itself (`content.errors.<code with "_">`). */
export const CONTENT_ERROR_CODES = [
  "content.item.not_found",
  "content.version.not_found",
  "content.anchor.not_found",
  "content.anchor.not_published",
  "content.anchor.edition_not_active",
  "content.item.archived",
  "content.item.open_version_exists",
  "content.item.has_open_version",
  "content.item.has_published_version",
  "content.version.not_editable",
  "content.version.invalid_transition",
  "content.version.version_conflict",
  "content.version.author_only",
  "content.review.self_review_forbidden",
  "content.restore.published_version_exists",
  "content.restore.target_not_restorable",
  "content.withdrawal.reason_required",
  "content.preview.not_published",
  "content.translation.required_language",
  "content.asset.not_found",
  "content.asset.invalid_upload",
  "content.asset.unsupported_type",
  "content.asset.too_large",
  "content.asset.limit_reached",
  "content.asset.storage_unavailable",
  "content.question.incomplete",
  "content.cq_question.incomplete",
  "content.preview.not_supported",
  "content.item.wrong_content_type",
  "content.order.conflict",
  "content.order.items_mismatch",
  "content.video.anchor_not_allowed",
  "content.video.not_found",
  "content.video.not_ready",
  "content.video.upload_in_progress",
  "content.video.provider_unavailable",
  "content.video.too_large",
  "content.video.upload_offset_mismatch",
  "content.video.invalid_upload_chunk",
] as const;

/**
 * L2.1: the kinds of a lesson (a TextNote version). Students see the lessons of an academic item grouped by kind; a
 * new version keeps its source's kind, and only a Draft's kind can change (then reviewed and published with it).
 */
export const LESSON_KINDS = [
  "Note",
  "Overview",
  "LearningObjectives",
  "Explanation",
  "Definition",
  "Formula",
  "FormulaSheet",
  "Example",
  "Application",
  "CommonMistakes",
  "StepByStep",
] as const;
export type LessonKind = (typeof LESSON_KINDS)[number];

/** L2.1: the most lessons one reorder may name (the API's limit). */
export const LESSON_ORDER_MAX_ITEMS = 200;

/**
 * L4/L6.2: the content types; a question's answer key (MCQ) or model answers (CQ) are visible to administrators only.
 * L3.1: a video lesson (only on a Topic or Subtopic; admin authoring and review only, no Student playback yet).
 */
export const CONTENT_TYPES = ["TextNote", "McqQuestion", "CqQuestion", "Video"] as const;
export type ContentType = (typeof CONTENT_TYPES)[number];

export const QUESTION_DIFFICULTIES = ["Easy", "Medium", "Hard"] as const;
export type QuestionDifficulty = (typeof QUESTION_DIFFICULTIES)[number];

export const CONTENT_PATHS = {
  items: "/api/v1/content/items",
  item: "/api/v1/content/items/{itemId}",
  archiveItem: "/api/v1/content/items/{itemId}/archive",
  preview: "/api/v1/content/items/{itemId}/preview",
  versions: "/api/v1/content/items/{itemId}/versions",
  version: "/api/v1/content/items/{itemId}/versions/{versionId}",
  assets: "/api/v1/content/items/{itemId}/versions/{versionId}/assets",
  asset: "/api/v1/content/items/{itemId}/versions/{versionId}/assets/{assetId}",
  questions: "/api/v1/content/questions",
  questionVersion: "/api/v1/content/questions/{itemId}/versions/{versionId}",
  questionDuplicates: "/api/v1/content/questions/{itemId}/duplicates",
  cqQuestions: "/api/v1/content/cq-questions",
  cqQuestionVersion: "/api/v1/content/cq-questions/{itemId}/versions/{versionId}",
  videos: "/api/v1/content/videos",
  videoVersion: "/api/v1/content/videos/{itemId}/versions/{versionId}",
  videoUpload: "/api/v1/content/videos/{itemId}/versions/{versionId}/upload",
  videoRefresh: "/api/v1/content/videos/{itemId}/versions/{versionId}/refresh",
  videoRemove: "/api/v1/content/videos/{itemId}/versions/{versionId}/video",
  videoPreview: "/api/v1/content/videos/{itemId}/versions/{versionId}/preview",
  lessons: "/api/v1/content/anchors/{anchorKind}/{anchorId}/lessons",
  lessonsOrder: "/api/v1/content/anchors/{anchorKind}/{anchorId}/lessons/order",
} as const satisfies Record<string, keyof paths>;

/** The version actions that take only the version token. */
export type VersionOperation = "submit" | "retract" | "approve-and-publish" | "archive";

export type TranslationInput = { languageCode: string; title: string; body: string };

const enc = encodeURIComponent;
const itemPath = (itemId: string) => CONTENT_PATHS.item.replace("{itemId}", enc(itemId));
const versionPath = (itemId: string, versionId: string) =>
  CONTENT_PATHS.version.replace("{itemId}", enc(itemId)).replace("{versionId}", enc(versionId));

type Signal = { signal?: AbortSignal };

/**
 * Request bodies carry exactly the fields of the API's request contracts (Contracts/Content/ContentContracts.cs),
 * built field by field, so nothing a caller passes along (such as the item and version ids, which belong in the
 * path only) can reach the API. The API takes resource identity from the route alone (C0 Defect B).
 */
const translationsBody = (translations: readonly TranslationInput[]): TranslationInput[] =>
  translations.map(({ languageCode, title, body }) => ({ languageCode, title, body }));

export async function listItems(
  client: Pick<ApiClient, "get">,
  anchorKind: AnchorKind,
  anchorId: string,
  page: number,
  options?: Signal & { contentType?: ContentType; kind?: LessonKind },
): Promise<ContentItemPage> {
  const { contentType, kind, ...signal } = options ?? {};
  return parseItemPage(
    await client.get<unknown>(CONTENT_PATHS.items, {
      query: {
        anchorKind,
        anchorId,
        page,
        pageSize: CONTENT_PAGE_SIZE,
        ...(contentType ? { contentType } : {}),
        ...(kind ? { kind } : {}),
      },
      ...signal,
    }),
  );
}

export async function getItem(
  client: Pick<ApiClient, "get">,
  itemId: string,
  options?: Signal,
): Promise<ContentItemDetail> {
  return parseItemDetail(await client.get<unknown>(itemPath(itemId), options));
}

/** One version with its full text (any version the caller may see; the item response leaves most texts out). */
export async function getVersion(
  client: Pick<ApiClient, "get">,
  itemId: string,
  versionId: string,
  options?: Signal,
): Promise<ContentVersion> {
  return parseVersion(await client.get<unknown>(versionPath(itemId, versionId), options));
}

export async function createTextNote(
  client: ApiClient,
  input: {
    anchorKind: AnchorKind;
    anchorId: string;
    translations: TranslationInput[];
    kind?: LessonKind;
  },
): Promise<ContentItemDetail> {
  return parseItemDetail(
    await client.post<unknown>(CONTENT_PATHS.items, {
      anchorKind: input.anchorKind,
      anchorId: input.anchorId,
      translations: translationsBody(input.translations),
      ...(input.kind ? { kind: input.kind } : {}),
    }),
  );
}

export async function createVersion(
  client: ApiClient,
  itemId: string,
  input: { sourceVersionId: string; version: string },
): Promise<ContentItemDetail> {
  return parseItemDetail(
    await client.post<unknown>(CONTENT_PATHS.versions.replace("{itemId}", enc(itemId)), {
      sourceVersionId: input.sourceVersionId,
      version: input.version,
    }),
  );
}

export async function saveDraft(
  client: ApiClient,
  itemId: string,
  versionId: string,
  input: { version: string; translations: TranslationInput[]; kind?: LessonKind },
): Promise<ContentItemDetail> {
  return parseItemDetail(
    await client.put<unknown>(versionPath(itemId, versionId), {
      version: input.version,
      translations: translationsBody(input.translations),
      ...(input.kind ? { kind: input.kind } : {}),
    }),
  );
}

export async function runVersionOperation(
  client: ApiClient,
  itemId: string,
  versionId: string,
  operation: VersionOperation,
  version: string,
): Promise<ContentItemDetail> {
  return parseItemDetail(
    await client.post<unknown>(`${versionPath(itemId, versionId)}/${operation}`, { version }),
  );
}

export async function requestRevision(
  client: ApiClient,
  itemId: string,
  versionId: string,
  input: { version: string; comment: string },
): Promise<ContentItemDetail> {
  return parseItemDetail(
    await client.post<unknown>(`${versionPath(itemId, versionId)}/request-revision`, {
      version: input.version,
      comment: input.comment,
    }),
  );
}

export async function withdrawVersion(
  client: ApiClient,
  itemId: string,
  versionId: string,
  input: { version: string; category: WithdrawalCategory; reason: string },
): Promise<ContentItemDetail> {
  return parseItemDetail(
    await client.post<unknown>(`${versionPath(itemId, versionId)}/withdraw`, {
      version: input.version,
      category: input.category,
      reason: input.reason,
    }),
  );
}

export async function restoreVersion(
  client: ApiClient,
  itemId: string,
  versionId: string,
  input: { version: string; reason: string },
): Promise<ContentItemDetail> {
  return parseItemDetail(
    await client.post<unknown>(`${versionPath(itemId, versionId)}/restore`, {
      version: input.version,
      reason: input.reason,
    }),
  );
}

export async function archiveItem(
  client: ApiClient,
  itemId: string,
  version: string,
): Promise<ContentItemDetail> {
  return parseItemDetail(
    await client.post<unknown>(CONTENT_PATHS.archiveItem.replace("{itemId}", enc(itemId)), {
      version,
    }),
  );
}

/**
 * C.2: sets (`preview: true`) or clears the free-preview designation. Only an item with a published version can be a
 * preview; a preview opens that item's published text to Students with approved class access, never its files.
 */
export async function setPreview(
  client: Pick<ApiClient, "put">,
  itemId: string,
  input: { preview: boolean; version: string },
): Promise<ContentItemDetail> {
  return parseItemDetail(
    await client.put<unknown>(CONTENT_PATHS.preview.replace("{itemId}", enc(itemId)), {
      preview: input.preview,
      version: input.version,
    }),
  );
}

// ---------------------------------------------------------------- lesson order (L2.1)

const lessonsPath = (path: string, anchorKind: AnchorKind, anchorId: string) =>
  path.replace("{anchorKind}", enc(anchorKind)).replace("{anchorId}", enc(anchorId));

/**
 * The lessons (active TextNote items) of one anchor in the order Students see them, as far as the caller can see
 * them, with the order's opaque `version` token. Any content permission reads it.
 */
export async function getLessonOrder(
  client: Pick<ApiClient, "get">,
  anchorKind: AnchorKind,
  anchorId: string,
  options?: Signal,
): Promise<LessonOrder> {
  return parseLessonOrder(
    await client.get<unknown>(lessonsPath(CONTENT_PATHS.lessons, anchorKind, anchorId), options),
  );
}

/**
 * Puts the listed lessons (exactly the ones the order answer named, each once) in this order (`content.author`;
 * not reviewed, always audited). A stale `version` is refused with `content.order.conflict`.
 */
export async function reorderLessons(
  client: Pick<ApiClient, "put">,
  anchorKind: AnchorKind,
  anchorId: string,
  input: { itemIds: readonly string[]; version: string },
): Promise<LessonOrder> {
  return parseLessonOrder(
    await client.put<unknown>(lessonsPath(CONTENT_PATHS.lessonsOrder, anchorKind, anchorId), {
      itemIds: [...input.itemIds],
      version: input.version,
    }),
  );
}

// ---------------------------------------------------------------- MCQ questions (L4)

/** One answer option in display order; `isCorrect` marks the key (single or multiple correct options). */
export type QuestionOptionInput = {
  isCorrect: boolean;
  texts: { languageCode: string; text: string }[];
};

/** A whole question: labels and stems (as translations: title = label, body = stem), difficulty, tags, options, explanations. */
export type QuestionInput = {
  translations: TranslationInput[];
  difficulty: QuestionDifficulty;
  tags: string[];
  options: QuestionOptionInput[];
  explanations: { languageCode: string; text: string }[];
};

const questionBody = (input: QuestionInput) => ({
  translations: translationsBody(input.translations),
  difficulty: input.difficulty,
  tags: [...input.tags],
  options: input.options.map((option) => ({
    isCorrect: option.isCorrect,
    texts: option.texts.map(({ languageCode, text }) => ({ languageCode, text })),
  })),
  explanations: input.explanations.map(({ languageCode, text }) => ({ languageCode, text })),
});

export async function createQuestion(
  client: Pick<ApiClient, "post">,
  input: QuestionInput & { anchorKind: AnchorKind; anchorId: string },
): Promise<ContentItemDetail> {
  return parseItemDetail(
    await client.post<unknown>(CONTENT_PATHS.questions, {
      anchorKind: input.anchorKind,
      anchorId: input.anchorId,
      ...questionBody(input),
    }),
  );
}

/** Replaces the whole question of the caller's Draft. */
export async function saveQuestionDraft(
  client: Pick<ApiClient, "put">,
  itemId: string,
  versionId: string,
  input: QuestionInput & { version: string },
): Promise<ContentItemDetail> {
  return parseItemDetail(
    await client.put<unknown>(
      CONTENT_PATHS.questionVersion
        .replace("{itemId}", enc(itemId))
        .replace("{versionId}", enc(versionId)),
      { version: input.version, ...questionBody(input) },
    ),
  );
}

/** OB-41: other questions of the class whose stem is exactly the same text (a warning; nothing is merged). */
export async function getQuestionDuplicates(
  client: Pick<ApiClient, "get">,
  itemId: string,
  options?: Signal,
): Promise<QuestionDuplicate[]> {
  return parseDuplicates(
    await client.get<unknown>(
      CONTENT_PATHS.questionDuplicates.replace("{itemId}", enc(itemId)),
      options,
    ),
  );
}

// ---------------------------------------------------------------- CQs (L6.2)

type CqText = { languageCode: string; text: string };

/** One sub-question in display order: whole marks (1–20), prompts, model answers and optional marking guides. */
export type CqPartInput = {
  marks: number;
  prompts: CqText[];
  modelAnswers: CqText[];
  markingGuides: CqText[];
};

/** A whole CQ: labels and stems (as translations: title = label, body = stem), difficulty, tags, sub-questions. */
export type CqQuestionInput = {
  translations: TranslationInput[];
  difficulty: QuestionDifficulty;
  tags: string[];
  parts: CqPartInput[];
};

const texts = (items: readonly CqText[]) =>
  items.map(({ languageCode, text }) => ({ languageCode, text }));

const cqQuestionBody = (input: CqQuestionInput) => ({
  translations: translationsBody(input.translations),
  difficulty: input.difficulty,
  tags: [...input.tags],
  parts: input.parts.map((part) => ({
    marks: part.marks,
    prompts: texts(part.prompts),
    modelAnswers: texts(part.modelAnswers),
    markingGuides: texts(part.markingGuides),
  })),
});

export async function createCqQuestion(
  client: Pick<ApiClient, "post">,
  input: CqQuestionInput & { anchorKind: AnchorKind; anchorId: string },
): Promise<ContentItemDetail> {
  return parseItemDetail(
    await client.post<unknown>(CONTENT_PATHS.cqQuestions, {
      anchorKind: input.anchorKind,
      anchorId: input.anchorId,
      ...cqQuestionBody(input),
    }),
  );
}

/** Replaces the whole CQ of the caller's Draft. */
export async function saveCqQuestionDraft(
  client: Pick<ApiClient, "put">,
  itemId: string,
  versionId: string,
  input: CqQuestionInput & { version: string },
): Promise<ContentItemDetail> {
  return parseItemDetail(
    await client.put<unknown>(
      CONTENT_PATHS.cqQuestionVersion
        .replace("{itemId}", enc(itemId))
        .replace("{versionId}", enc(versionId)),
      { version: input.version, ...cqQuestionBody(input) },
    ),
  );
}

// ---------------------------------------------------------------- files of a version (OB-61)

/**
 * The API's file rules (ContentAssetFiles.cs), mirrored so the interface can explain a problem before uploading.
 * The API checks every upload again (type from the file's bytes, size, the per-version limit) and stays the authority.
 */
export const ASSET_KINDS = ["Pdf", "Png", "Jpeg", "Webp"] as const;
export type AssetKind = (typeof ASSET_KINDS)[number];
export const ASSET_MAX_BYTES = 25 * 1024 * 1024;
export const ASSET_MAX_PER_VERSION = 20;
/** For the file picker only (a convenience; not a check). */
export const ASSET_ACCEPT =
  ".pdf,.png,.jpg,.jpeg,.webp,application/pdf,image/png,image/jpeg,image/webp";

const EXTENSION_KINDS: Record<string, AssetKind> = {
  pdf: "Pdf",
  png: "Png",
  jpg: "Jpeg",
  jpeg: "Jpeg",
  webp: "Webp",
};

/** The kind a file name's extension names (case-insensitive), or `undefined`. */
export function assetKindOfName(name: string): AssetKind | undefined {
  const dot = name.lastIndexOf(".");
  if (dot < 0) return undefined;
  const extension = name.slice(dot + 1).toLowerCase();
  return Object.hasOwn(EXTENSION_KINDS, extension) ? EXTENSION_KINDS[extension] : undefined;
}

const startsWith = (bytes: Uint8Array, prefix: readonly number[], offset = 0) =>
  bytes.length >= offset + prefix.length &&
  prefix.every((value, index) => bytes[offset + index] === value);

/** The kind the first bytes of a file prove (the same signatures as the API), or `undefined`. */
export function assetKindOfSignature(bytes: Uint8Array): AssetKind | undefined {
  if (startsWith(bytes, [0x25, 0x50, 0x44, 0x46, 0x2d])) return "Pdf"; // %PDF-
  if (startsWith(bytes, [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a])) return "Png";
  if (startsWith(bytes, [0xff, 0xd8, 0xff])) return "Jpeg";
  if (
    startsWith(bytes, [0x52, 0x49, 0x46, 0x46]) &&
    startsWith(bytes, [0x57, 0x45, 0x42, 0x50], 8)
  ) {
    return "Webp"; // RIFF....WEBP
  }
  return undefined;
}

export type AssetFileProblem =
  "limitReached" | "unsupportedType" | "empty" | "tooLarge" | "typeMismatch";

/**
 * What would make the API refuse this file, checked in the API's order where it matters; `undefined` when none.
 * Reads only the first 12 bytes of the file, never the whole file.
 */
export async function checkAssetFile(
  file: Pick<File, "name" | "size" | "slice">,
  existingCount: number,
): Promise<AssetFileProblem | undefined> {
  if (existingCount >= ASSET_MAX_PER_VERSION) return "limitReached";
  const kind = assetKindOfName(file.name);
  if (!kind) return "unsupportedType";
  if (file.size === 0) return "empty";
  if (file.size > ASSET_MAX_BYTES) return "tooLarge";
  const header = new Uint8Array(await file.slice(0, 12).arrayBuffer());
  return assetKindOfSignature(header) === kind ? undefined : "typeMismatch";
}

const assetsPath = (itemId: string, versionId: string) =>
  CONTENT_PATHS.assets.replace("{itemId}", enc(itemId)).replace("{versionId}", enc(versionId));
const assetPath = (itemId: string, versionId: string, assetId: string) =>
  CONTENT_PATHS.asset
    .replace("{itemId}", enc(itemId))
    .replace("{versionId}", enc(versionId))
    .replace("{assetId}", enc(assetId));

/** Uploads one file to the caller's own Draft (multipart field `file`), reporting progress. */
export async function uploadAsset(
  upload: Uploader,
  itemId: string,
  versionId: string,
  file: File,
  options?: { onProgress?: (progress: UploadProgress) => void; signal?: AbortSignal },
): Promise<ContentAsset> {
  const form = new FormData();
  form.append("file", file, file.name);
  return parseAsset(await upload<unknown>(assetsPath(itemId, versionId), form, options));
}

export async function deleteAsset(
  client: Pick<ApiClient, "delete">,
  itemId: string,
  versionId: string,
  assetId: string,
): Promise<void> {
  await client.delete<unknown>(assetPath(itemId, versionId, assetId));
}

/**
 * The download path of a file. The browser follows its absolute URL itself (the API answers with an attachment,
 * authorized by the session cookie on every request), so the file goes straight to disk, never into page memory.
 */
export const assetDownloadPath = (itemId: string, versionId: string, assetId: string) =>
  assetPath(itemId, versionId, assetId);

// ---------------------------------------------------------------- video lessons (L3.1)

/** L3.1: the anchors a video lesson may belong to (owner decision D2; the API and the database enforce it). */
export const VIDEO_ANCHOR_KINDS: readonly AnchorKind[] = ["Topic", "Subtopic"];
export const allowsVideo = (anchorKind: AnchorKind) => VIDEO_ANCHOR_KINDS.includes(anchorKind);

/**
 * The upload address this interface sends a file to with the session (cookies and the anti-forgery token): only the
 * API's own development upload path (the fake provider). Any other relative address is refused, so the session never
 * goes anywhere else.
 */
const API_VIDEO_UPLOAD_PATH = /^\/api\/v1\/content\/video-uploads\/[A-Za-z0-9_-]+\/[0-9a-f]{64}$/;
export const isApiVideoUploadUrl = (uploadUrl: string) => API_VIDEO_UPLOAD_PATH.test(uploadUrl);

/**
 * L3.2a: where a reserved upload goes. The API's own path is sent with the session; a video provider's address must be
 * an absolute `https` URL without credentials or a fragment, and is sent without the session (no cookie, no header of
 * ours). The provider's host is not fixed here: the page's Content Security Policy (`connect-src`) decides which
 * hosts the browser may reach. Anything else is refused unsent.
 */
export function videoUploadTarget(uploadUrl: string): VideoUploadTarget | undefined {
  if (isApiVideoUploadUrl(uploadUrl)) return { kind: "api", path: uploadUrl };
  if (!/^https:\/\//i.test(uploadUrl)) return undefined;
  let url: URL;
  try {
    url = new URL(uploadUrl);
  } catch {
    return undefined;
  }
  if (url.protocol !== "https:" || url.username || url.password || url.hash || !url.hostname) {
    return undefined;
  }
  return { kind: "provider", url: url.href };
}

const videoActionPath = (
  template:
    | typeof CONTENT_PATHS.videoVersion
    | typeof CONTENT_PATHS.videoUpload
    | typeof CONTENT_PATHS.videoRefresh
    | typeof CONTENT_PATHS.videoRemove
    | typeof CONTENT_PATHS.videoPreview,
  itemId: string,
  versionId: string,
) => template.replace("{itemId}", enc(itemId)).replace("{versionId}", enc(versionId));

/** Creates a video lesson (a Draft with its title and description per language; the video is uploaded after). */
export async function createVideo(
  client: Pick<ApiClient, "post">,
  input: { anchorKind: AnchorKind; anchorId: string; translations: readonly TranslationInput[] },
): Promise<ContentItemDetail> {
  return parseItemDetail(
    await client.post<unknown>(CONTENT_PATHS.videos, {
      anchorKind: input.anchorKind,
      anchorId: input.anchorId,
      translations: translationsBody(input.translations),
    }),
  );
}

/** Replaces the title and description of the caller's video Draft. */
export async function saveVideoDraft(
  client: Pick<ApiClient, "put">,
  itemId: string,
  versionId: string,
  input: { version: string; translations: readonly TranslationInput[] },
): Promise<ContentItemDetail> {
  return parseItemDetail(
    await client.put<unknown>(videoActionPath(CONTENT_PATHS.videoVersion, itemId, versionId), {
      version: input.version,
      translations: translationsBody(input.translations),
    }),
  );
}

/**
 * Reserves a new video for the caller's Draft (with the version's token) and the file's exact size in bytes: its
 * one-time resumable upload address (L3.2a; a size above the limit is refused with `content.video.too_large`).
 */
export async function reserveVideoUpload(
  client: Pick<ApiClient, "post">,
  itemId: string,
  versionId: string,
  version: string,
  sizeBytes: number,
): Promise<ContentVideoUpload> {
  return parseVideoUpload(
    await client.post<unknown>(videoActionPath(CONTENT_PATHS.videoUpload, itemId, versionId), {
      version,
      sizeBytes,
    }),
  );
}

/** Thrown when an upload address is not one this interface may send a file to (see videoUploadTarget). */
export class UnsupportedVideoUploadError extends Error {
  constructor() {
    super("The video upload address is not supported.");
    this.name = "UnsupportedVideoUploadError";
  }
}

/** Sends the file to its reserved upload address (resumable, tus), reporting progress. */
export async function uploadVideoFile(
  upload: VideoUploader,
  uploadUrl: string,
  file: File,
  options?: VideoUploadOptions,
): Promise<void> {
  const target = videoUploadTarget(uploadUrl);
  if (!target) throw new UnsupportedVideoUploadError();
  await upload(target, file, options);
}

/** Asks the API to check the processing status of the version's video with the provider. */
export async function refreshVideo(
  client: Pick<ApiClient, "post">,
  itemId: string,
  versionId: string,
): Promise<ContentVideo> {
  return parseVideo(
    await client.post<unknown>(videoActionPath(CONTENT_PATHS.videoRefresh, itemId, versionId)),
  );
}

/** Removes the video of the caller's Draft. */
export async function removeVideo(
  client: Pick<ApiClient, "delete">,
  itemId: string,
  versionId: string,
): Promise<void> {
  await client.delete<unknown>(videoActionPath(CONTENT_PATHS.videoRemove, itemId, versionId));
}

/** A short-lived staff preview of the version's ready video. */
export async function previewVideo(
  client: Pick<ApiClient, "post">,
  itemId: string,
  versionId: string,
): Promise<ContentVideoPreview> {
  return parseVideoPreview(
    await client.post<unknown>(videoActionPath(CONTENT_PATHS.videoPreview, itemId, versionId)),
  );
}
