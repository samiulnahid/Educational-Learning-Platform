import type { AnchorKind } from "@/features/content/api";
import {
  parseCandidates,
  parseReservation,
  parseStudentTestPage,
  parseTest,
  parseTestAttempt,
  parseTestPage,
  type QuestionReservation,
  type StudentTestPage,
  type Test,
  type TestAttempt,
  type TestCandidate,
  type TestPage,
} from "@/features/test/schemas";
import type { ApiClient } from "@/lib/api/client";
import type { paths } from "@/lib/api/schema";

/**
 * Timed and scheduled MCQ tests (L6.1; docs/api/README.md). Admin: `exam.manage` creates and edits Drafts (the author
 * only), publishes another administrator's Draft (the exact published version of every question is pinned), unpublishes
 * a test nobody attempted, archives, and reserves questions for tests (never offered in practice quizzes);
 * `content.preview` sets the free-preview designation; reads need either. Student: the published tests of a visible
 * anchor of an approved class, an attempt with the server's deadline (no grace period), answers saved one by one, and the
 * score, key and explanations only once the window has closed. The API decides every request; this code displays its
 * answers and never decides time, access or grades.
 */

export const TEST_PATHS = {
  tests: "/api/v1/tests",
  test: "/api/v1/tests/{testId}",
  preview: "/api/v1/tests/{testId}/preview",
  candidates: "/api/v1/tests/question-candidates",
  reservation: "/api/v1/tests/question-reservations/{itemId}",
  myTests: "/api/v1/me/tests",
  startAttempt: "/api/v1/me/tests/{testId}/attempts",
  attempt: "/api/v1/me/test-attempts/{attemptId}",
  answer: "/api/v1/me/test-attempts/{attemptId}/answers/{position}",
  submit: "/api/v1/me/test-attempts/{attemptId}/submit",
} as const satisfies Record<string, keyof paths>;

export const TEST_PAGE_SIZE = 20;

/** The test error codes the interface explains itself (`test.errors.<code with "_">`). */
export const TEST_ERROR_CODES = [
  "assessment.test.not_found",
  "assessment.test.not_editable",
  "assessment.test.invalid_transition",
  "assessment.test.version_conflict",
  "assessment.test.title_required_language",
  "assessment.test.archived",
  "assessment.test.preview_not_published",
  "assessment.test.author_only",
  "assessment.test.self_publish_forbidden",
  "assessment.test.question_invalid",
  "assessment.test.question_unavailable",
  "assessment.test.question_not_reserved",
  "assessment.test.window_passed",
  "assessment.test.has_attempts",
  "assessment.test.not_open",
  "assessment.test.closed",
  "assessment.test.attempt_limit_reached",
  "assessment.test.questions_changed",
  "assessment.test_attempt.not_found",
  "assessment.test_attempt.finished",
  "assessment.test_attempt.invalid_answer",
  "assessment.reservation.not_a_question",
  "assessment.reservation.in_use",
  "content.subscription_required",
  "content.anchor.not_found",
  "content.anchor.not_published",
  "content.item.not_found",
] as const;

export type TestAction = "publish" | "unpublish" | "archive";
export type TestTextInput = { languageCode: string; title: string; description: string | null };
export type TestInput = {
  translations: TestTextInput[];
  durationMinutes: number;
  /** UTC instants (ISO 8601). */
  opensAt: string;
  closesAt: string;
  maxAttempts: number;
  questionItemIds: string[];
};

const enc = encodeURIComponent;
const testPath = (id: string) => TEST_PATHS.test.replace("{testId}", enc(id));
const attemptPath = (id: string) => TEST_PATHS.attempt.replace("{attemptId}", enc(id));
type Signal = { signal?: AbortSignal };

/** Exactly the fields of CreateTestRequest / UpdateTestRequest besides the anchor and the version. */
const body = (input: TestInput) => ({
  translations: input.translations.map(({ languageCode, title, description }) => ({
    languageCode,
    title,
    description,
  })),
  durationMinutes: input.durationMinutes,
  opensAt: input.opensAt,
  closesAt: input.closesAt,
  maxAttempts: input.maxAttempts,
  questionItemIds: [...input.questionItemIds],
});

export async function listTests(
  client: Pick<ApiClient, "get">,
  anchorKind: AnchorKind,
  anchorId: string,
  page: number,
  options?: Signal,
): Promise<TestPage> {
  return parseTestPage(
    await client.get<unknown>(TEST_PATHS.tests, {
      query: { anchorKind, anchorId, page, pageSize: TEST_PAGE_SIZE },
      ...options,
    }),
  );
}

/** The published MCQ questions at or below the anchor that a test of it may use (with their reservation). */
export async function listCandidates(
  client: Pick<ApiClient, "get">,
  anchorKind: AnchorKind,
  anchorId: string,
  options?: Signal,
): Promise<TestCandidate[]> {
  return parseCandidates(
    await client.get<unknown>(TEST_PATHS.candidates, {
      query: { anchorKind, anchorId },
      ...options,
    }),
  );
}

export async function createTest(
  client: Pick<ApiClient, "post">,
  input: TestInput & { anchorKind: AnchorKind; anchorId: string },
): Promise<Test> {
  return parseTest(
    await client.post<unknown>(TEST_PATHS.tests, {
      anchorKind: input.anchorKind,
      anchorId: input.anchorId,
      ...body(input),
    }),
  );
}

export async function updateTest(
  client: Pick<ApiClient, "put">,
  id: string,
  input: TestInput & { version: string },
): Promise<Test> {
  return parseTest(
    await client.put<unknown>(testPath(id), { version: input.version, ...body(input) }),
  );
}

export async function runTestAction(
  client: Pick<ApiClient, "post">,
  id: string,
  action: TestAction,
  version: string,
): Promise<Test> {
  return parseTest(await client.post<unknown>(`${testPath(id)}/${action}`, { version }));
}

export async function setTestPreview(
  client: Pick<ApiClient, "put">,
  id: string,
  input: { preview: boolean; version: string },
): Promise<Test> {
  return parseTest(
    await client.put<unknown>(TEST_PATHS.preview.replace("{testId}", enc(id)), {
      preview: input.preview,
      version: input.version,
    }),
  );
}

/** Reserves a question for tests (it leaves the practice pool) or releases it (refused while an open test uses it). */
export async function setReservation(
  client: Pick<ApiClient, "put">,
  itemId: string,
  reserved: boolean,
): Promise<QuestionReservation> {
  return parseReservation(
    await client.put<unknown>(TEST_PATHS.reservation.replace("{itemId}", enc(itemId)), {
      reserved,
    }),
  );
}

// ---- Student ----

export async function listMyTests(
  client: Pick<ApiClient, "get">,
  anchorKind: AnchorKind,
  anchorId: string,
  page: number,
  options?: Signal,
): Promise<StudentTestPage> {
  return parseStudentTestPage(
    await client.get<unknown>(TEST_PATHS.myTests, {
      query: { anchorKind, anchorId, page, pageSize: TEST_PAGE_SIZE },
      ...options,
    }),
  );
}

/** Starts an attempt, or answers the Student's attempt in progress (one at a time per test). */
export async function startTestAttempt(
  client: Pick<ApiClient, "post">,
  testId: string,
): Promise<TestAttempt> {
  return parseTestAttempt(
    await client.post<unknown>(TEST_PATHS.startAttempt.replace("{testId}", enc(testId))),
  );
}

/** One of the Student's attempts; the server finishes it first when its deadline has passed. */
export async function getTestAttempt(
  client: Pick<ApiClient, "get">,
  id: string,
  options?: Signal,
): Promise<TestAttempt> {
  return parseTestAttempt(await client.get<unknown>(attemptPath(id), options));
}

/** Saves (replaces) the selection of one question; an empty list clears it. Refused at or after the deadline (409). */
export async function saveTestAnswer(
  client: Pick<ApiClient, "put">,
  id: string,
  position: number,
  optionIds: readonly string[],
): Promise<TestAttempt> {
  return parseTestAttempt(
    await client.put<unknown>(
      TEST_PATHS.answer.replace("{attemptId}", enc(id)).replace("{position}", String(position)),
      { optionIds: [...optionIds] },
    ),
  );
}

/** Finishes the attempt with its saved answers (Expired instead when the deadline has passed). */
export async function submitTestAttempt(
  client: Pick<ApiClient, "post">,
  id: string,
): Promise<TestAttempt> {
  return parseTestAttempt(
    await client.post<unknown>(TEST_PATHS.submit.replace("{attemptId}", enc(id))),
  );
}
