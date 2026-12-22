import { MISTAKE_ERROR_CODES } from "@/features/student-mistakes/api";
import type { Mistake } from "@/features/student-mistakes/schemas";
import {
  REVISION_DEFAULT_QUESTIONS,
  REVISION_MAX_QUESTIONS,
} from "@/features/student-mistakes/schemas";
import { attemptHref } from "@/features/quiz/labels";
import { testAttemptHref } from "@/features/test/labels";
import { type ApiErrorMessageKey, getUserFacingMessage, isApiError } from "@/lib/api/errors";

/** Display helpers of the mistake views (L8a). The API decides every state; these only pick texts and links. */

export const myMistakesHref = "/student/mistakes";

export const myClassMistakesHref = (classId: string) =>
  `${myMistakesHref}?class=${encodeURIComponent(classId)}`;

export const revisionAttemptHref = (attemptId: string) => `/student/revision-attempts/${attemptId}`;

/** The page of the attempt in which the mistake was last made (that page keeps its own access checks). */
export function lastWrongHref(mistake: Pick<Mistake, "lastWrongKind" | "lastWrongAttemptId">) {
  switch (mistake.lastWrongKind) {
    case "Quiz":
      return attemptHref(mistake.lastWrongAttemptId);
    case "Test":
      return testAttemptHref(mistake.lastWrongAttemptId);
    case "Revision":
      return revisionAttemptHref(mistake.lastWrongAttemptId);
  }
}

/** The number of questions offered first: the default, but never more than can be practised or than the API allows. */
export const defaultRevisionSize = (revisable: number) =>
  Math.max(1, Math.min(REVISION_DEFAULT_QUESTIONS, revisable, REVISION_MAX_QUESTIONS));

/** The choices of revision size: 5, 10, 20 and 50 up to what can be practised, and always that number itself. */
export function revisionSizes(revisable: number): number[] {
  const cap = Math.min(revisable, REVISION_MAX_QUESTIONS);
  if (cap < 1) return [];
  const sizes = [5, 10, 20, 50].filter((size) => size < cap);
  return [...sizes, cap];
}

const KNOWN = new Set<string>(MISTAKE_ERROR_CODES);

/** `studentMistakes.errors.<code with "_">` for the revision error codes, otherwise the shared API message. */
export function mistakeErrorMessage(
  error: unknown,
  t: (key: string) => string,
  tApi: (key: ApiErrorMessageKey) => string,
): string {
  if (isApiError(error) && KNOWN.has(error.code)) {
    return t(`errors.${error.code.replace(/[^A-Za-z0-9]/g, "_")}`);
  }
  return getUserFacingMessage(error, tApi);
}
