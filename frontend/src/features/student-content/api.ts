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
 */

type Schemas = components["schemas"];

export type MyContentItem =
  Schemas["LearningPlatform.Contracts.Content.StudentContentItemResponse"];
export type MyContentItemDetail =
  Schemas["LearningPlatform.Contracts.Content.StudentContentItemDetailResponse"];

/** How the Student may open a lesson: a free preview, through a subscription, or not at all. */
export const CONTENT_ACCESS = ["Preview", "Subscribed", "Locked"] as const;
export type ContentAccess = (typeof CONTENT_ACCESS)[number];

export const SUBSCRIPTION_REQUIRED = "content.subscription_required";

export const STUDENT_CONTENT_PATHS = {
  items: "/api/v1/me/content",
  item: "/api/v1/me/content/items/{itemId}",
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
