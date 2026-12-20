import { expect, test } from "@playwright/test";

import { listMyMistakes, MISTAKE_PATHS, startRevision } from "@/features/student-mistakes/api";
import {
  defaultRevisionSize,
  lastWrongHref,
  mistakeErrorMessage,
  revisionSizes,
} from "@/features/student-mistakes/labels";
import {
  parseMistakePage,
  parseMistakeSummary,
  parseRevisionAttempt,
} from "@/features/student-mistakes/schemas";
import type { ApiClient } from "@/lib/api/client";
import { ApiError, CLIENT_ERROR_CODES } from "@/lib/api/errors";

import bnMistakes from "../../messages/bn/studentMistakes.json";
import enMistakes from "../../messages/en/studentMistakes.json";

/** L8a mistakes without a browser: the runtime checks, the request shapes, the revision sizes, links and error texts. */

const mistake = {
  versionId: "v1",
  itemId: "i1",
  classId: "c6",
  status: "Open",
  wrongCount: 2,
  firstWrongAt: "2026-12-18T10:00:00Z",
  lastWrongAt: "2026-12-19T10:00:00Z",
  resolvedAt: null,
  stem: "What is 2 + 2?",
  language: "en",
  isFallback: false,
  revision: "Available",
  lastWrongKind: "Quiz",
  lastWrongAttemptId: "a1",
};

test("the runtime checks accept the contract and refuse a wrong shape", () => {
  expect(
    parseMistakeSummary({
      classes: [
        {
          classId: "c6",
          grade: 6,
          open: 2,
          resolved: 1,
          revisable: 1,
          inProgressRevisionAttemptId: null,
        },
      ],
    }).classes[0]!.revisable,
  ).toBe(1);
  const page = parseMistakePage({
    items: [mistake],
    page: 1,
    pageSize: 20,
    totalCount: 1,
    totalPages: 1,
  });
  expect(page.items[0]!.revision).toBe("Available");
  expect(() =>
    parseMistakePage({
      items: [{ ...mistake, revision: "Maybe" }],
      page: 1,
      pageSize: 20,
      totalCount: 1,
      totalPages: 1,
    }),
  ).toThrow(ApiError);
  expect(() =>
    parseMistakePage({
      items: [{ ...mistake, wrongCount: 0 }],
      page: 1,
      pageSize: 20,
      totalCount: 1,
      totalPages: 1,
    }),
  ).toThrow(ApiError);
  try {
    parseMistakeSummary({ classes: [{ classId: "c6", grade: 13 }] });
    throw new Error("accepted");
  } catch (error) {
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).code).toBe(CLIENT_ERROR_CODES.invalidResponse);
  }
  const attempt = parseRevisionAttempt({
    id: "r1",
    classId: "c6",
    grade: 6,
    status: "InProgress",
    startedAt: "2026-12-20T10:00:00Z",
    submittedAt: null,
    questionCount: 1,
    correctCount: null,
    questions: [
      {
        position: 1,
        stem: "Q",
        language: "en",
        isFallback: false,
        selectMultiple: false,
        options: [{ id: "o1", text: "4" }],
        selectedOptionIds: null,
        isCorrect: null,
        correctOptionIds: null,
        explanation: null,
      },
    ],
  });
  expect(attempt.questions).toHaveLength(1);
});

test("the list request always names the class and sends the status only when set", async () => {
  const calls: { path: string; query: unknown }[] = [];
  const client = {
    get: async (path: string, options?: { query?: unknown }) => {
      calls.push({ path, query: options?.query });
      return { items: [], page: 1, pageSize: 20, totalCount: 0, totalPages: 0 };
    },
  } as unknown as Pick<ApiClient, "get">;

  await listMyMistakes(client, { classId: "c6", status: null, page: 1 });
  await listMyMistakes(client, { classId: "c6", status: "Resolved", page: 2 });

  expect(calls).toEqual([
    { path: MISTAKE_PATHS.mistakes, query: { classId: "c6", page: 1, pageSize: 20 } },
    {
      path: MISTAKE_PATHS.mistakes,
      query: { classId: "c6", status: "Resolved", page: 2, pageSize: 20 },
    },
  ]);
});

test("starting a revision sends exactly the class and the number of questions", async () => {
  const calls: { path: string; body: unknown }[] = [];
  const client = {
    post: async (path: string, body: unknown) => {
      calls.push({ path, body });
      return {
        id: "r1",
        classId: "c6",
        grade: 6,
        status: "InProgress",
        startedAt: "2026-12-20T10:00:00Z",
        questionCount: 1,
        questions: [],
      };
    },
  } as unknown as Pick<ApiClient, "post">;

  await startRevision(client, { classId: "c6", questionCount: 5 });

  expect(calls).toEqual([
    { path: MISTAKE_PATHS.startRevision, body: { classId: "c6", questionCount: 5 } },
  ]);
});

test("revision sizes stop at what can be practised and at the API's limit", () => {
  expect(revisionSizes(0)).toEqual([]);
  expect(revisionSizes(1)).toEqual([1]);
  expect(revisionSizes(7)).toEqual([5, 7]);
  expect(revisionSizes(10)).toEqual([5, 10]);
  expect(revisionSizes(34)).toEqual([5, 10, 20, 34]);
  expect(revisionSizes(80)).toEqual([5, 10, 20, 50]);
  expect(defaultRevisionSize(3)).toBe(3);
  expect(defaultRevisionSize(40)).toBe(10);
  expect(defaultRevisionSize(0)).toBe(1);
});

test("a mistake links to the attempt where it was last made", () => {
  expect(lastWrongHref({ lastWrongKind: "Quiz", lastWrongAttemptId: "a1" })).toBe(
    "/student/quiz-attempts/a1",
  );
  expect(lastWrongHref({ lastWrongKind: "Test", lastWrongAttemptId: "a2" })).toBe(
    "/student/test-attempts/a2",
  );
  expect(lastWrongHref({ lastWrongKind: "Revision", lastWrongAttemptId: "a3" })).toBe(
    "/student/revision-attempts/a3",
  );
});

test("revision errors have their own texts; others use the shared message", () => {
  const t = (key: string) => `mistakes:${key}`;
  const tApi = (key: string) => `api:${key}`;
  expect(
    mistakeErrorMessage(
      new ApiError({ status: 422, code: "assessment.revision.no_questions", title: "x" }),
      t,
      tApi,
    ),
  ).toBe("mistakes:errors.assessment_revision_no_questions");
  expect(
    mistakeErrorMessage(new ApiError({ status: 500, code: "server.error", title: "x" }), t, tApi),
  ).toMatch(/^api:/);
  for (const key of Object.keys(enMistakes.errors)) {
    expect(key).toMatch(/^[a-z_]+$/);
  }
});

test("both languages have the same mistake texts", () => {
  const keys = (value: unknown, prefix = ""): string[] =>
    typeof value === "object" && value !== null
      ? Object.entries(value).flatMap(([key, child]) => keys(child, `${prefix}${key}.`))
      : [prefix];
  expect(keys(bnMistakes).sort()).toEqual(keys(enMistakes).sort());
});
