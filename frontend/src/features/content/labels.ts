import { CONTENT_ERROR_CODES, type AnchorKind } from "@/features/content/api";
import { type ApiErrorMessageKey, getUserFacingMessage, isApiError } from "@/lib/api/errors";

/**
 * Interface labels of content governance (C0). Stable API identifiers become message keys in the
 * `content` namespace (dots and hyphens become `_`).
 */
export function contentMessageKey(code: string): string {
  return code.replace(/[^A-Za-z0-9]/g, "_");
}

/** What the signed-in user may be offered (the API decides every request). */
export type ContentAbilities = {
  userId: string;
  canAuthor: boolean;
  canReview: boolean;
  canWithdraw: boolean;
  /** C.2: may set or clear the free-preview designation of a published item. */
  canPreview: boolean;
  /** L5: holds a content permission (the items of an anchor can be listed). */
  canReadContent: boolean;
  /** L5: may configure and publish practice quizzes (`quiz.manage`). */
  canManageQuizzes: boolean;
  /** L6.1: may create, publish and archive timed tests and reserve questions (`exam.manage`). */
  canManageTests: boolean;
  /** L6.3: may grade CQ answers of timed tests (`exam.grade`). */
  canGrade: boolean;
};

/** The admin content pages: the items of one anchor, and one item. */
export const anchorContentHref = (kind: AnchorKind, anchorId: string) =>
  `/admin/content/${kind.toLowerCase()}/${anchorId}`;
export const itemHref = (itemId: string) => `/admin/content/items/${itemId}`;

const KNOWN = new Set<string>(CONTENT_ERROR_CODES);

/**
 * A message that is safe to show: for the content error codes the interface's own bilingual text
 * (`content.errors.<code>`), otherwise the shared API error message. Never server internals.
 */
export function contentErrorMessage(
  error: unknown,
  t: (key: string) => string,
  tApi: (key: ApiErrorMessageKey) => string,
): string {
  if (isApiError(error) && KNOWN.has(error.code)) {
    return t(`errors.${contentMessageKey(error.code)}`);
  }
  return getUserFacingMessage(error, tApi);
}

/** The anchor kind of a route segment (`class`, `subject` …); `undefined` for anything else. */
export function anchorKindOfSegment(segment: string): AnchorKind | undefined {
  const kinds: Record<string, AnchorKind> = {
    class: "Class",
    subject: "Subject",
    chapter: "Chapter",
    topic: "Topic",
    subtopic: "Subtopic",
  };
  return Object.hasOwn(kinds, segment) ? kinds[segment] : undefined;
}
