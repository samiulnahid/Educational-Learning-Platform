import type { Page } from "@/features/academic/api";
import type { AnchorKind } from "@/features/content/api";
import { parseMyContentItem, parseMyContentPage } from "@/features/student-content/schemas";
import type { ApiClient } from "@/lib/api/client";
import type { components, paths } from "@/lib/api/schema";

/**
 * Student published-content reading (C.2; API `GET /api/v1/me/content` and `GET /api/v1/me/content/items/{itemId}`).
 * The API decides everything, as two independent checks: approved class access (with an active account and a
 * confirmed email) for every answer, then a subscription entitlement for the text — except for a free preview,
 * which opens its published text without one (never its files). A lesson outside the Student's classes, hidden, or
 * unpublished is answered `404`; a locked lesson is listed with its title only and its text is answered `403`
 * (`content.subscription_required`). This code only displays the answers.
 *
 * L2.1: every lesson carries its kind, and lessons come in the order their authors set. A lesson opened through a
 * subscription also lists the files of its published version, each downloaded from `…/files/{assetId}` (the API
 * checks approved class access and the subscription again on every download; a free preview never opens files).
 */

type Schemas = components["schemas"];

export type MyContentItem =
  Schemas["LearningPlatform.Contracts.Content.StudentContentItemResponse"];
export type MyContentItemDetail =
  Schemas["LearningPlatform.Contracts.Content.StudentContentItemDetailResponse"];
export type MyContentFile =
  Schemas["LearningPlatform.Contracts.Content.StudentContentFileResponse"];

/** How the Student may open a lesson: a free preview, through a subscription, or not at all. */
export const CONTENT_ACCESS = ["Preview", "Subscribed", "Locked"] as const;
export type ContentAccess = (typeof CONTENT_ACCESS)[number];

export const SUBSCRIPTION_REQUIRED = "content.subscription_required";

export const STUDENT_CONTENT_PATHS = {
  items: "/api/v1/me/content",
  item: "/api/v1/me/content/items/{itemId}",
  file: "/api/v1/me/content/items/{itemId}/files/{assetId}",
} as const satisfies Record<string, keyof paths>;

export const STUDENT_CONTENT_PAGE_SIZE = 20;

type Signal = { signal?: AbortSignal };

export async function listMyContent(
  client: Pick<ApiClient, "get">,
  anchorKind: AnchorKind,
  anchorId: string,
  page: number,
  options?: Signal,
): Promise<Page<MyContentItem>> {
  return parseMyContentPage(
    await client.get<unknown>(STUDENT_CONTENT_PATHS.items, {
      query: { anchorKind, anchorId, page, pageSize: STUDENT_CONTENT_PAGE_SIZE },
      ...options,
    }),
  );
}

/**
 * The download path of a file of a lesson. The browser follows its absolute URL itself (an attachment, authorized by
 * the session cookie), so the file goes straight to disk, never into page memory.
 */
export const myContentFilePath = (itemId: string, fileId: string) =>
  STUDENT_CONTENT_PATHS.file
    .replace("{itemId}", encodeURIComponent(itemId))
    .replace("{assetId}", encodeURIComponent(fileId));

export async function getMyContentItem(
  client: Pick<ApiClient, "get">,
  itemId: string,
  options?: Signal,
): Promise<MyContentItemDetail> {
  return parseMyContentItem(
    await client.get<unknown>(
      STUDENT_CONTENT_PATHS.item.replace("{itemId}", encodeURIComponent(itemId)),
      options,
    ),
  );
}
