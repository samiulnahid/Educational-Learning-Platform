import { TEST_ERROR_CODES } from "@/features/test/api";
import { type ApiErrorMessageKey, getUserFacingMessage, isApiError } from "@/lib/api/errors";

/** The Student page of a test attempt. */
export const testAttemptHref = (attemptId: string) => `/student/test-attempts/${attemptId}`;

const KNOWN = new Set<string>(TEST_ERROR_CODES);

/** `test.errors.<code with "_">` for the test error codes, otherwise the shared API message. Never server internals. */
export function testErrorMessage(
  error: unknown,
  t: (key: string) => string,
  tApi: (key: ApiErrorMessageKey) => string,
): string {
  if (isApiError(error) && KNOWN.has(error.code)) {
    return t(`errors.${error.code.replace(/[^A-Za-z0-9]/g, "_")}`);
  }
  return getUserFacingMessage(error, tApi);
}

/** Whether a failure means the attempt is no longer InProgress (deadline passed, submitted elsewhere). */
export function isAttemptFinished(error: unknown): boolean {
  return isApiError(error) && error.code === "assessment.test_attempt.finished";
}

/** A pinned question whose item has since published another version: new attempts are refused until it is replaced. */
export function isStalePin(question: {
  versionId?: string | null;
  publishedVersionId?: string | null;
}): boolean {
  return Boolean(question.versionId) && question.versionId !== question.publishedVersionId;
}
