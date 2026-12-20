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

/** The page that shows an attempt (the existing quiz or test attempt page; its own access checks apply). */
export const historyItemHref = (item: Pick<AttemptHistoryItem, "kind" | "attemptId">) =>
  item.kind === "Quiz" ? attemptHref(item.attemptId) : testAttemptHref(item.attemptId);
