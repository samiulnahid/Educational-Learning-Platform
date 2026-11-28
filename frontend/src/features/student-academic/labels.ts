import { type ApiErrorMessageKey, getUserFacingMessage, isApiError } from "@/lib/api/errors";

/**
 * Links and error texts of Student browsing (C.1c). Class names are interface labels by grade
 * (`academic.classes.grade9`), never stored text; subject, chapter, topic and subtopic names come
 * from the API in the language it chose (with `isFallback`).
 */

export const myClassesHref = "/student/classes";
export const myClassHref = (classId: string) => `/student/classes/${classId}`;
export const mySubjectHref = (subjectId: string) => `/student/subjects/${subjectId}`;

/**
 * Whether the API answered that the item is not available to this Student: missing, hidden, or in a
 * class the Student does not have. The API answers all of these alike with `404`
 * (`academic.class.not_found`, `academic.subject.not_found`, `academic.chapter.not_found`), so the
 * page shows one message and nothing leaks.
 */
export function isNotAvailable(error: unknown): boolean {
  return isApiError(error) && error.status === 404;
}

/** Whether the API refused the request for this role (only Students may browse; the panel guard redirects others). */
export function isForbidden(error: unknown): boolean {
  return isApiError(error) && error.status === 403;
}

/** A message that is safe to show for any other failure (client errors, 5xx, the API's localized detail). */
export function loadErrorMessage(
  error: unknown,
  tApi: (key: ApiErrorMessageKey) => string,
): string {
  return getUserFacingMessage(error, tApi);
}
