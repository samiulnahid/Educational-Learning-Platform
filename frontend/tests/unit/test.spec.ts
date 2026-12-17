import { expect, test } from "@playwright/test";

import {
  claimGradingAttempt,
  createTest,
  gradeCqPart,
  releaseTestResults,
  saveTestAnswer,
  saveTestCqAnswer,
  setReservation,
  startTestAttempt,
  submitTestAttempt,
  TEST_ERROR_CODES,
  unassignGradingAttempt,
  updateTest,
} from "@/features/test/api";
import { isAttemptFinished, isStalePin, testErrorMessage } from "@/features/test/labels";
import {
  parseGradingAttempt,
  parseStudentTestPage,
  parseTest,
  parseTestAttempt,
  parseTestGrading,
} from "@/features/test/schemas";
import {
  emptyTestForm,
  fromLocalInput,
  moveQuestion,
  testFormOf,
  toLocalInput,
  toTestInput,
  validateTestForm,
} from "@/features/test/test-form";
import {
  createAutosaver,
  formatRemaining,
  remainingMs,
  type SaveStatus,
  serverOffset,
} from "@/features/test/timing";
import { NOT_EFFECTIVE_YET } from "@/features/roles/permission-set";
import type { ApiClient } from "@/lib/api/client";
import { ApiError, CLIENT_ERROR_CODES } from "@/lib/api/errors";
import { hasContentOrQuizAccess, PERMISSIONS } from "@/lib/auth/permissions";

import bnRoles from "../../messages/bn/roles.json";
import enRoles from "../../messages/en/roles.json";
import bnTest from "../../messages/bn/test.json";
import enTest from "../../messages/en/test.json";

/**
 * L6.1 timed tests without a browser: the form checks mirror the API, times are entered in the viewer's zone and sent
 * as UTC instants, bodies carry exactly their contract fields, answers save in order per question, the countdown only
 * displays the server's deadline, and nothing of the key or the score is parsed into an attempt before release.
 */

const LANGUAGES = ["bn", "en"];

function filledForm() {
  const form = emptyTestForm(LANGUAGES, new Date(2026, 11, 20, 9, 30));
  form.texts.bn = { title: " সাপ্তাহিক পরীক্ষা ", description: "" };
  form.questionItemIds = ["q1", "q2"];
  return form;
}

test("A complete test passes and becomes the API's body; the window is entered locally and sent as UTC", () => {
  const form = filledForm();
  expect(form.opensAt).toBe("2026-12-20T10:00");
  expect(form.closesAt).toBe("2026-12-21T10:00");
  expect(validateTestForm(form, LANGUAGES, "bn")).toEqual({});
  expect(toTestInput(form, LANGUAGES)).toEqual({
    translations: [{ languageCode: "bn", title: "সাপ্তাহিক পরীক্ষা", description: null }],
    durationMinutes: 30,
    opensAt: new Date(2026, 11, 20, 10, 0).toISOString(),
    closesAt: new Date(2026, 11, 21, 10, 0).toISOString(),
    maxAttempts: 1,
    questionItemIds: ["q1", "q2"],
  });
});

test("The test form refuses what the API refuses", () => {
  const check = (change: (form: ReturnType<typeof filledForm>) => void) => {
    const form = filledForm();
    change(form);
    return validateTestForm(form, LANGUAGES, "bn");
  };
  expect(check((form) => (form.texts.bn!.title = ""))["texts.bn.title"]).toBe(
    "defaultLanguageRequired",
  );
  expect(
    check((form) => (form.texts.en = { title: "", description: "only" }))["texts.en.title"],
  ).toBe("titleRequired");
  expect(check((form) => (form.texts.bn!.title = "x".repeat(201)))["texts.bn.title"]).toBe(
    "titleTooLong",
  );
  expect(check((form) => (form.durationMinutes = "0")).durationMinutes).toBe("durationRange");
  expect(check((form) => (form.durationMinutes = "601")).durationMinutes).toBe("durationRange");
  expect(check((form) => (form.durationMinutes = "1.5")).durationMinutes).toBe("durationRange");
  expect(check((form) => (form.maxAttempts = "11")).maxAttempts).toBe("attemptsRange");
  expect(check((form) => (form.maxAttempts = "0")).maxAttempts).toBe("attemptsRange");
  expect(check((form) => (form.opensAt = "")).opensAt).toBe("dateRequired");
  expect(check((form) => (form.closesAt = "2026-02-31T10:00")).closesAt).toBe("dateRequired");
  expect(check((form) => (form.closesAt = form.opensAt)).closesAt).toBe("windowOrder");
  expect(check((form) => (form.questionItemIds = [])).questions).toBe("questionsRequired");
  expect(check((form) => (form.questionItemIds = ["q1", "q1"])).questions).toBe("questionsTooMany");
  expect(
    check((form) => (form.questionItemIds = Array.from({ length: 101 }, (_, i) => `q${i}`)))
      .questions,
  ).toBe("questionsTooMany");
});

test("Local inputs round-trip an instant; questions move within bounds", () => {
  const instant = new Date(2026, 5, 1, 23, 5).toISOString();
  expect(fromLocalInput(toLocalInput(instant))).toBe(instant);
  expect(fromLocalInput("2026-06-01 23:05")).toBeUndefined();
  expect(moveQuestion(["a", "b", "c"], 1, -1)).toEqual(["b", "a", "c"]);
  expect(moveQuestion(["a", "b", "c"], 1, 1)).toEqual(["a", "c", "b"]);
  expect(moveQuestion(["a", "b", "c"], 0, -1)).toEqual(["a", "b", "c"]);
  expect(moveQuestion(["a", "b", "c"], 2, 1)).toEqual(["a", "b", "c"]);
});

const testResponse = {
  id: "t",
  classId: "c",
  anchorKind: "Subject",
  anchorId: "s",
  status: "Published",
  isPreview: false,
  translations: [{ languageCode: "bn", title: "পরীক্ষা", description: null }],
  durationMinutes: 45,
  opensAt: "2026-12-20T04:00:00Z",
  closesAt: "2026-12-20T08:00:00Z",
  maxAttempts: 2,
  questions: [
    {
      position: 2,
      itemId: "b",
      versionId: "v2",
      publishedVersionId: "v2b",
      title: "B",
      difficulty: "Easy",
      isReserved: true,
    },
    {
      position: 1,
      itemId: "a",
      versionId: "v1",
      publishedVersionId: "v1",
      title: "A",
      difficulty: null,
      isReserved: true,
    },
  ],
  questionCount: 2,
  attemptCount: 3,
  createdBy: "u1",
  createdAt: "2026-12-15T00:00:00Z",
  publishedAt: "2026-12-15T01:00:00Z",
  publishedBy: "u2",
  version: "17",
};

test("A test fills the editor in question order; a corrected question shows as a stale pin", () => {
  const test = parseTest(testResponse);
  const form = testFormOf(test, LANGUAGES);
  expect(form.questionItemIds).toEqual(["a", "b"]);
  expect(form.durationMinutes).toBe("45");
  expect(form.maxAttempts).toBe("2");
  expect(fromLocalInput(form.opensAt)).toBe("2026-12-20T04:00:00.000Z");
  expect(form.texts.en).toEqual({ title: "", description: "" });
  expect(test.questions.filter(isStalePin).map((question) => question.itemId)).toEqual(["b"]);
  expect(isStalePin({ versionId: null, publishedVersionId: "v" })).toBe(false);
  expect(() => parseTest({ ...testResponse, status: "Closed" })).toThrow(ApiError);
});

test("Test requests carry exactly their contract fields", async () => {
  const calls: { method: string; path: string; body?: unknown }[] = [];
  const record =
    (method: string) =>
    async (path: string, body?: unknown): Promise<unknown> => {
      calls.push({ method, path, body });
      throw new ApiError({ status: 499, code: "stop", title: "stop" });
    };
  const client = {
    post: record("POST"),
    put: record("PUT"),
    get: record("GET"),
  } as unknown as ApiClient;
  const input = { ...toTestInput(filledForm(), LANGUAGES), extra: "dropped" } as ReturnType<
    typeof toTestInput
  >;
  await expect(
    createTest(client, { ...input, anchorKind: "Subject", anchorId: "s" }),
  ).rejects.toThrow();
  await expect(updateTest(client, "t/1", { ...input, version: "7" })).rejects.toThrow();
  await expect(setReservation(client, "i", true)).rejects.toThrow();
  await expect(startTestAttempt(client, "t 1")).rejects.toThrow();
  await expect(saveTestAnswer(client, "a", 3, ["o1"])).rejects.toThrow();
  await expect(submitTestAttempt(client, "a")).rejects.toThrow();

  expect(calls.map((call) => `${call.method} ${call.path}`)).toEqual([
    "POST /api/v1/tests",
    "PUT /api/v1/tests/t%2F1",
    "PUT /api/v1/tests/question-reservations/i",
    "POST /api/v1/me/tests/t%201/attempts",
    "PUT /api/v1/me/test-attempts/a/answers/3",
    "POST /api/v1/me/test-attempts/a/submit",
  ]);
  const fields = [
    "closesAt",
    "durationMinutes",
    "maxAttempts",
    "opensAt",
    "questionItemIds",
    "translations",
  ];
  expect(Object.keys(calls[0]!.body as object).sort()).toEqual(
    ["anchorId", "anchorKind", ...fields].sort(),
  );
  expect(Object.keys(calls[1]!.body as object).sort()).toEqual([...fields, "version"].sort());
  expect(calls[2]!.body).toEqual({ reserved: true });
  expect(calls[3]!.body).toBeUndefined();
  expect(calls[4]!.body).toEqual({ optionIds: ["o1"] });
  expect(calls[5]!.body).toBeUndefined();
});

const attemptQuestion = {
  position: 1,
  stem: "?",
  language: "bn",
  isFallback: false,
  selectMultiple: false,
  options: [{ id: "o1", text: "A" }],
  selectedOptionIds: ["o1"],
  isCorrect: null,
  correctOptionIds: null,
  explanation: null,
};
const attemptResponse = {
  id: "a",
  testId: "t",
  testTitle: "T",
  status: "InProgress",
  attemptNumber: 1,
  startedAt: "2026-12-20T04:00:00Z",
  deadlineAt: "2026-12-20T04:30:00Z",
  finishedAt: null,
  serverNow: "2026-12-20T04:10:00Z",
  questionCount: 1,
  resultsAvailableAt: "2026-12-20T08:00:00Z",
  resultsReleased: false,
  correctCount: null,
  questions: [attemptQuestion],
};

test("Attempts parse strictly; before release a finished attempt has no score and no questions", () => {
  const attempt = parseTestAttempt(attemptResponse);
  expect(attempt.questions[0]!.correctOptionIds).toBeNull();
  const finished = parseTestAttempt({
    ...attemptResponse,
    status: "Expired",
    finishedAt: attemptResponse.deadlineAt,
    questions: [],
  });
  expect([finished.correctCount, finished.questions.length, finished.resultsReleased]).toEqual([
    null,
    0,
    false,
  ]);
  expect(() => parseTestAttempt({ ...attemptResponse, status: "Graded" })).toThrow(ApiError);
  try {
    parseTestAttempt({
      ...attemptResponse,
      questions: [{ ...attemptQuestion, selectedOptionIds: null }],
    });
    throw new Error("parsed");
  } catch (error) {
    expect((error as ApiError).code).toBe(CLIENT_ERROR_CODES.invalidResponse);
  }
  const page = parseStudentTestPage({
    items: [
      {
        id: "t",
        anchorKind: "Class",
        anchorId: "c",
        classId: "c",
        access: "Preview",
        title: "T",
        description: null,
        language: "bn",
        isFallback: false,
        questionCount: 2,
        durationMinutes: 30,
        opensAt: "2026-12-20T04:00:00Z",
        closesAt: "2026-12-20T08:00:00Z",
        maxAttempts: 1,
        attemptsUsed: 1,
        state: "Open",
        resultsReleased: false,
        inProgressAttemptId: null,
        lastResult: null,
        serverNow: "2026-12-20T05:00:00Z",
      },
    ],
    page: 1,
    pageSize: 20,
    totalCount: 1,
    totalPages: 1,
  });
  expect(page.items[0]!.state).toBe("Open");
});

test("L6.3 CQ and grading requests carry exactly their contract fields", async () => {
  const calls: { method: string; path: string; body?: unknown }[] = [];
  const record =
    (method: string) =>
    async (path: string, body?: unknown): Promise<unknown> => {
      calls.push({ method, path, body });
      throw new ApiError({ status: 499, code: "stop", title: "stop" });
    };
  const client = { post: record("POST"), put: record("PUT") } as unknown as ApiClient;
  await expect(saveTestCqAnswer(client, "a", 2, "p/1", "My answer")).rejects.toThrow();
  await expect(releaseTestResults(client, "t", "9")).rejects.toThrow();
  await expect(claimGradingAttempt(client, "a")).rejects.toThrow();
  await expect(unassignGradingAttempt(client, "a")).rejects.toThrow();
  await expect(gradeCqPart(client, "a", "p", { marks: 3, comment: null })).rejects.toThrow();
  expect(calls.map((call) => `${call.method} ${call.path}`)).toEqual([
    "PUT /api/v1/me/test-attempts/a/cq-answers/2/parts/p%2F1",
    "POST /api/v1/tests/t/release-results",
    "POST /api/v1/grading/attempts/a/claim",
    "POST /api/v1/grading/attempts/a/unassign",
    "PUT /api/v1/grading/attempts/a/parts/p",
  ]);
  expect(calls.map((call) => call.body)).toEqual([
    { text: "My answer" },
    { version: "9" },
    undefined,
    undefined,
    { marks: 3, comment: null },
  ]);
});

test("L6.3: CQ questions parse with their parts; older payloads default to MCQ; grading is blind", () => {
  const plain = parseTestAttempt(attemptResponse);
  expect([plain.questions[0]!.contentType, plain.hasCqQuestions, plain.cqMarks]).toEqual([
    "McqQuestion",
    false,
    undefined,
  ]);
  const cqPart = {
    partId: "p",
    position: 1,
    maxMarks: 3,
    prompt: "Explain",
    language: "bn",
    isFallback: false,
    answer: "draft",
    marks: null,
    comment: null,
    modelAnswer: null,
  };
  const mixed = parseTestAttempt({
    ...attemptResponse,
    questionCount: 2,
    hasCqQuestions: true,
    mcqQuestionCount: 1,
    cqMarks: null,
    cqMaxMarks: 3,
    questions: [
      attemptQuestion,
      {
        ...attemptQuestion,
        position: 2,
        options: [],
        selectedOptionIds: [],
        contentType: "CqQuestion",
        cqParts: [cqPart],
      },
    ],
  });
  expect(mixed.questions[1]!.cqParts![0]!.answer).toBe("draft");
  expect([mixed.mcqQuestionCount, mixed.cqMaxMarks]).toEqual([1, 3]);
  expect(() =>
    parseTestAttempt({
      ...attemptResponse,
      questions: [{ ...attemptQuestion, contentType: "Essay" }],
    }),
  ).toThrow(ApiError);

  const queue = parseTestGrading({
    testId: "t",
    hasCqQuestions: true,
    closesAt: "2026-12-20T08:00:00Z",
    resultsReleasedAt: null,
    attemptCount: 1,
    ungradedPartCount: 2,
    canRelease: false,
    attempts: [
      {
        attemptId: "a",
        status: "Submitted",
        finishedAt: "2026-12-20T05:00:00Z",
        isAssigned: false,
        isAssignedToMe: false,
        partCount: 2,
        gradedCount: 0,
        marks: 0,
        maxMarks: 5,
        studentId: "never-kept",
      },
    ],
  });
  // Extra fields are dropped: nothing identifies a Student in what the interface keeps.
  expect(Object.keys(queue.attempts[0]!)).not.toContain("studentId");
  const grading = parseGradingAttempt({
    attemptId: "a",
    testId: "t",
    status: "Submitted",
    finishedAt: null,
    isAssignedToMe: true,
    resultsReleasedAt: null,
    marks: 0,
    maxMarks: 3,
    questions: [
      {
        position: 2,
        versionId: "v",
        stimuli: [{ languageCode: "bn", label: "", stimulus: "S" }],
        parts: [
          {
            partId: "p",
            position: 1,
            maxMarks: 3,
            prompts: [{ languageCode: "bn", text: "Explain" }],
            modelAnswers: [{ languageCode: "bn", text: "M" }],
            markingGuides: [{ languageCode: "bn", text: "G" }],
            answer: "draft",
            marks: null,
            comment: null,
            gradedAt: null,
          },
        ],
      },
    ],
  });
  expect(grading.questions[0]!.parts[0]!.markingGuides[0]!.text).toBe("G");
});

test("The autosaver also keys CQ parts by text and sends only the latest text", async () => {
  const sent: string[] = [];
  const releases: (() => void)[] = [];
  const saver = createAutosaver<string, string>(
    (key, text) =>
      new Promise<void>((resolve) => {
        sent.push(`${key}=${text}`);
        releases.push(resolve);
      }),
    () => {},
  );
  saver.change("2|p", "a");
  saver.change("2|p", "ab");
  saver.change("2|p", "");
  expect(sent).toEqual(["2|p=a"]);
  releases.shift()!();
  await new Promise((resolve) => setTimeout(resolve, 0));
  // An empty text (a cleared answer) is still sent.
  expect(sent).toEqual(["2|p=a", "2|p="]);
});

test("The countdown follows the server's clock and never goes below zero", () => {
  // The browser clock runs 2 minutes behind the server's.
  const receivedAt = Date.parse("2026-12-20T04:08:00Z");
  const offset = serverOffset("2026-12-20T04:10:00Z", receivedAt);
  expect(offset).toBe(120_000);
  expect(remainingMs("2026-12-20T04:30:00Z", offset, receivedAt)).toBe(20 * 60_000);
  expect(remainingMs("2026-12-20T04:30:00Z", offset, receivedAt + 20 * 60_000)).toBe(0);
  expect(remainingMs("2026-12-20T04:30:00Z", offset, receivedAt + 60 * 60_000)).toBe(0);
  expect(serverOffset("not a date", receivedAt)).toBe(0);
  expect(formatRemaining(20 * 60_000)).toBe("20:00");
  expect(formatRemaining(3_600_000 + 61_000)).toBe("1:01:01");
  expect(formatRemaining(1)).toBe("0:01");
  expect(formatRemaining(0)).toBe("0:00");
});

test("Autosave sends one request at a time per question, and only the latest pending selection", async () => {
  const sent: string[] = [];
  const statuses: string[] = [];
  const releases: (() => void)[] = [];
  const saver = createAutosaver(
    (position, ids) =>
      new Promise<void>((resolve) => {
        sent.push(`${position}:${ids.join("+")}`);
        releases.push(resolve);
      }),
    (position, status: SaveStatus) => statuses.push(`${position}:${status}`),
  );
  saver.change(1, ["a"]);
  saver.change(1, ["b"]);
  saver.change(1, ["c"]);
  saver.change(2, ["x"]);
  expect(sent).toEqual(["1:a", "2:x"]);
  expect(saver.busy()).toBe(true);
  releases.shift()!();
  await new Promise((resolve) => setTimeout(resolve, 0));
  // Only the latest of the changes made meanwhile follows.
  expect(sent).toEqual(["1:a", "2:x", "1:c"]);
  releases.shift()!();
  releases.shift()!();
  await new Promise((resolve) => setTimeout(resolve, 0));
  expect(saver.busy()).toBe(false);
  expect(statuses.filter((status) => status.endsWith("saved")).sort()).toEqual([
    "1:saved",
    "2:saved",
  ]);

  // A failure is reported with its error; after stop() nothing more is sent.
  const failing = createAutosaver(
    () =>
      Promise.reject(
        new ApiError({ status: 409, code: "assessment.test_attempt.finished", title: "x" }),
      ),
    (position, status, error) => {
      if (status === "failed") {
        expect(isAttemptFinished(error)).toBe(true);
        failing.stop();
      }
    },
  );
  failing.change(1, ["a"]);
  await new Promise((resolve) => setTimeout(resolve, 0));
  failing.change(1, ["b"]);
  expect(failing.busy()).toBe(false);

  // resume() accepts changes again after a stop (a remount).
  const resent: string[] = [];
  const remounted = createAutosaver(
    async (_position, ids) => {
      resent.push(ids.join(","));
    },
    () => {},
  );
  remounted.stop();
  remounted.change(1, ["x"]);
  remounted.resume();
  remounted.change(1, ["y"]);
  await new Promise((resolve) => setTimeout(resolve, 0));
  expect(resent).toEqual(["y"]);
});

test("Every test text exists in Bangla and English; the exam permissions are labelled and gated", () => {
  for (const catalog of [enTest, bnTest])
    for (const code of TEST_ERROR_CODES)
      expect(
        (catalog.errors as Record<string, string>)[code.replace(/[^A-Za-z0-9]/g, "_")],
        code,
      ).toBeTruthy();
  for (const roles of [enRoles, bnRoles]) {
    expect((roles.groups as Record<string, string>).exam).toBeTruthy();
    const permissions = roles.permissions as Record<string, { label: string }>;
    expect(permissions.exam_manage?.label).toBeTruthy();
    expect(permissions.exam_grade?.label).toBeTruthy();
  }
  expect(
    testErrorMessage(
      new ApiError({ status: 422, code: "assessment.test.question_not_reserved", title: "x" }),
      (key) => key,
      () => "generic",
    ),
  ).toBe("errors.assessment_test_question_not_reserved");
  expect(
    testErrorMessage(
      new ApiError({ status: 500, code: "server.error", title: "x" }),
      (key) => key,
      () => "generic",
    ),
  ).not.toContain("server.error");
  expect([PERMISSIONS.examManage, PERMISSIONS.examGrade]).toEqual(["exam.manage", "exam.grade"]);
  expect(hasContentOrQuizAccess({ permissions: ["exam.manage"] })).toBe(true);
  // L6.3: graders reach the anchor pages of their classes, and exam.grade is effective.
  expect(hasContentOrQuizAccess({ permissions: ["exam.grade"] })).toBe(true);
  expect(NOT_EFFECTIVE_YET).not.toContain("exam.grade");
  expect(NOT_EFFECTIVE_YET).not.toContain("exam.manage");
});
