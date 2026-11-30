import type { ApiClient } from "@/lib/api/client";
import type { paths } from "@/lib/api/schema";
import {
  type ContentItemDetail,
  type ContentItemPage,
  parseItemDetail,
  parseItemPage,
} from "@/features/content/schemas";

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
  "content.translation.required_language",
] as const;

export const CONTENT_PATHS = {
  items: "/api/v1/content/items",
  item: "/api/v1/content/items/{itemId}",
  archiveItem: "/api/v1/content/items/{itemId}/archive",
  versions: "/api/v1/content/items/{itemId}/versions",
  version: "/api/v1/content/items/{itemId}/versions/{versionId}",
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
  options?: Signal,
): Promise<ContentItemPage> {
  return parseItemPage(
    await client.get<unknown>(CONTENT_PATHS.items, {
      query: { anchorKind, anchorId, page, pageSize: CONTENT_PAGE_SIZE },
      ...options,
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

export async function createTextNote(
  client: ApiClient,
  input: { anchorKind: AnchorKind; anchorId: string; translations: TranslationInput[] },
): Promise<ContentItemDetail> {
  return parseItemDetail(
    await client.post<unknown>(CONTENT_PATHS.items, {
      anchorKind: input.anchorKind,
      anchorId: input.anchorId,
      translations: translationsBody(input.translations),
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
  input: { version: string; translations: TranslationInput[] },
): Promise<ContentItemDetail> {
  return parseItemDetail(
    await client.put<unknown>(versionPath(itemId, versionId), {
      version: input.version,
      translations: translationsBody(input.translations),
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
