import type {
  AttemptHistoryItem,
  PracticeProgress,
  TestProgress,
} from "@/features/student-progress/schemas";
import { attemptHref } from "@/features/quiz/labels";
import { testAttemptHref } from "@/features/test/labels";

/**
 * Display helpers of the progress views (L7a). Only coverage and accuracy, computed from the API's raw counts (decision
 * D4): no mastery label, level or threshold. MCQ accuracy and CQ marks are always computed and shown apart (D3).
 */

export const myProgressHref = "/student/progress";

/** A whole percentage (0–100) of `part` in `whole`, or `null` when there is nothing to measure. */
export function percentOf(part: number, whole: number): number | null {
  if (whole <= 0) return null;
  return Math.round((Math.min(part, whole) / whole) * 100);
}

/** Practice coverage: attempted quizzes of the available ones. */
export const practiceCoverage = (practice: PracticeProgress) =>
  percentOf(practice.attempted, practice.available);

/** Practice accuracy: correct answers in the latest attempt of each attempted quiz. */
export const practiceAccuracy = (practice: PracticeProgress) =>
  percentOf(practice.correctCount, practice.questionCount);

/** Test coverage: attempted tests of the opened ones. */
export const testCoverage = (tests: TestProgress) => percentOf(tests.attempted, tests.available);

/** Test MCQ accuracy, over released results only. */
export const testMcqAccuracy = (tests: TestProgress) =>
  percentOf(tests.mcqCorrectCount, tests.mcqQuestionCount);

/**
 * Whether the totals show an MCQ accuracy line: yes when released MCQ results exist, and while nothing is released yet
 * ("no released results"); no when the only released results are CQ marks (tests with CQs only), which show on their own.
 */
export const showsMcqAccuracy = (tests: TestProgress) =>
  tests.mcqQuestionCount > 0 || tests.cqMaxMarks === 0;

/**
 * The parts of a history item's result, each only when it applies: the MCQ part only when the attempt had MCQs, the CQ
 * part only when the test has CQs. Both are `null` until the results are available (the API sends no numbers before).
 */
export function historyResult(
  item: Pick<
    AttemptHistoryItem,
    "resultsAvailable" | "correctCount" | "mcqQuestionCount" | "cqMarks" | "cqMaxMarks"
  >,
): {
  mcq: { correct: number; total: number } | null;
  cq: { marks: number; max: number } | null;
} {
  if (!item.resultsAvailable) return { mcq: null, cq: null };
  return {
    mcq:
      item.mcqQuestionCount != null && item.mcqQuestionCount > 0
        ? { correct: item.correctCount ?? 0, total: item.mcqQuestionCount }
        : null,
    cq:
      item.cqMaxMarks != null && item.cqMaxMarks > 0
        ? { marks: item.cqMarks ?? 0, max: item.cqMaxMarks }
        : null,
  };
}

/** The page that shows an attempt (the existing quiz or test attempt page; its own access checks apply). */
export const historyItemHref = (item: Pick<AttemptHistoryItem, "kind" | "attemptId">) =>
  item.kind === "Quiz" ? attemptHref(item.attemptId) : testAttemptHref(item.attemptId);
