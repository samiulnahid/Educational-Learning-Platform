import { expect, test } from "@playwright/test";

import { listMyAttempts, PROGRESS_PATHS } from "@/features/student-progress/api";
import {
  historyItemHref,
  historyResult,
  percentOf,
  practiceAccuracy,
  practiceCoverage,
  showsMcqAccuracy,
  testCoverage,
  testMcqAccuracy,
} from "@/features/student-progress/labels";
import {
  parseAttemptHistory,
  parseClassProgress,
  parseProgressSummary,
} from "@/features/student-progress/schemas";
import type { ApiClient } from "@/lib/api/client";
import { ApiError, CLIENT_ERROR_CODES } from "@/lib/api/errors";

import bnProgress from "../../messages/bn/studentProgress.json";
import enProgress from "../../messages/en/studentProgress.json";

/** L7a progress without a browser: coverage and accuracy from raw counts only, the runtime checks, the request shape. */

const zero = {
  practice: { available: 0, attempted: 0, correctCount: 0, questionCount: 0 },
  tests: {
    available: 0,
    attempted: 0,
    awaitingResults: 0,
    mcqCorrectCount: 0,
    mcqQuestionCount: 0,
    cqMarks: 0,
    cqMaxMarks: 0,
  },
};

test("percentOf rounds to whole percentages and has no value without a denominator", () => {
  expect(percentOf(1, 3)).toBe(33);
  expect(percentOf(2, 3)).toBe(67);
  expect(percentOf(0, 4)).toBe(0);
  expect(percentOf(4, 4)).toBe(100);
  expect(percentOf(5, 4)).toBe(100);
  expect(percentOf(0, 0)).toBeNull();
});

test("coverage and accuracy come from the matching counts, MCQ and CQ never mixed", () => {
  const practice = { available: 4, attempted: 2, correctCount: 7, questionCount: 10 };
  expect(practiceCoverage(practice)).toBe(50);
  expect(practiceAccuracy(practice)).toBe(70);
  const tests = {
    ...zero.tests,
    available: 3,
    attempted: 1,
    mcqCorrectCount: 4,
    mcqQuestionCount: 5,
    cqMarks: 1,
    cqMaxMarks: 10,
  };
  expect(testCoverage(tests)).toBe(33);
  // The CQ marks (10%) never change the MCQ accuracy (80%).
  expect(testMcqAccuracy(tests)).toBe(80);
});

test("a test with CQs only shows no MCQ line; mixed and MCQ-only tests keep theirs", () => {
  const released = {
    resultsAvailable: true,
    correctCount: 0,
    mcqQuestionCount: 0,
    cqMarks: 7,
    cqMaxMarks: 10,
  };
  expect(historyResult(released)).toEqual({ mcq: null, cq: { marks: 7, max: 10 } });
  expect(historyResult({ ...released, correctCount: 1, mcqQuestionCount: 2 })).toEqual({
    mcq: { correct: 1, total: 2 },
    cq: { marks: 7, max: 10 },
  });
  expect(
    historyResult({
      resultsAvailable: true,
      correctCount: 3,
      mcqQuestionCount: 5,
      cqMarks: null,
      cqMaxMarks: null,
    }),
  ).toEqual({ mcq: { correct: 3, total: 5 }, cq: null });
  // Unreleased: nothing, whatever numbers were passed.
  expect(historyResult({ ...released, resultsAvailable: false })).toEqual({ mcq: null, cq: null });

  // Totals: CQ marks released with no MCQ result hide the MCQ line; nothing released keeps "no released results".
  expect(showsMcqAccuracy({ ...zero.tests, cqMarks: 7, cqMaxMarks: 10 })).toBe(false);
  expect(showsMcqAccuracy(zero.tests)).toBe(true);
  expect(
    showsMcqAccuracy({ ...zero.tests, mcqCorrectCount: 1, mcqQuestionCount: 2, cqMaxMarks: 10 }),
  ).toBe(true);
});

test("an attempt links to its own quiz or test attempt page", () => {
  expect(historyItemHref({ kind: "Quiz", attemptId: "a1" })).toBe("/student/quiz-attempts/a1");
  expect(historyItemHref({ kind: "Test", attemptId: "a2" })).toBe("/student/test-attempts/a2");
});

test("the runtime checks accept the contract and refuse a wrong shape", () => {
  expect(
    parseProgressSummary({ classes: [{ classId: "c", grade: 6, totals: zero }] }).classes,
  ).toHaveLength(1);
  expect(parseClassProgress({ classId: "c", grade: 9, totals: zero, subjects: [] }).grade).toBe(9);
  const item = {
    kind: "Test",
    attemptId: "a",
    activityId: "t",
    classId: "c",
    title: "Weekly",
    language: "en",
    isFallback: false,
    status: "Expired",
    attemptNumber: 1,
    questionCount: 3,
    startedAt: "2026-12-20T10:00:00Z",
    finishedAt: null,
    resultsAvailable: false,
    correctCount: null,
    mcqQuestionCount: null,
    cqMarks: null,
    cqMaxMarks: null,
  };
  expect(
    parseAttemptHistory({ items: [item], page: 1, pageSize: 20, totalCount: 1, totalPages: 1 })
      .items[0]!.status,
  ).toBe("Expired");

  for (const wrong of [
    { classes: [{ classId: "c", grade: 4, totals: zero }] },
    {
      classes: [
        {
          classId: "c",
          grade: 6,
          totals: { ...zero, practice: { ...zero.practice, attempted: -1 } },
        },
      ],
    },
  ]) {
    try {
      parseProgressSummary(wrong);
      throw new Error("accepted");
    } catch (error) {
      expect(error).toBeInstanceOf(ApiError);
      expect((error as ApiError).code).toBe(CLIENT_ERROR_CODES.invalidResponse);
    }
  }
  expect(() =>
    parseAttemptHistory({
      items: [{ ...item, kind: "Lesson" }],
      page: 1,
      pageSize: 20,
      totalCount: 1,
      totalPages: 1,
    }),
  ).toThrow(ApiError);
});

test("the history request sends only the filters that are set", async () => {
  const calls: { path: string; query: unknown }[] = [];
  const client = {
    get: async (path: string, options?: { query?: unknown }) => {
      calls.push({ path, query: options?.query });
      return { items: [], page: 1, pageSize: 20, totalCount: 0, totalPages: 0 };
    },
  } as unknown as Pick<ApiClient, "get">;

  await listMyAttempts(client, { kind: null, classId: null, page: 1 });
  await listMyAttempts(client, { kind: "Test", classId: "c6", page: 2 });

  expect(calls).toEqual([
    { path: PROGRESS_PATHS.attempts, query: { page: 1, pageSize: 20 } },
    {
      path: PROGRESS_PATHS.attempts,
      query: { kind: "Test", classId: "c6", page: 2, pageSize: 20 },
    },
  ]);
});

test("both languages have the same progress texts", () => {
  const keys = (value: unknown, prefix = ""): string[] =>
    typeof value === "object" && value !== null
      ? Object.entries(value).flatMap(([key, child]) => keys(child, `${prefix}${key}.`))
      : [prefix];
  expect(keys(bnProgress).sort()).toEqual(keys(enProgress).sort());
});
