import { expect, test } from "@playwright/test";

import { CONTENT_ERROR_CODES, createQuestion, saveQuestionDraft } from "@/features/content/api";
import { contentMessageKey } from "@/features/content/labels";
import {
  emptyQuestionForm,
  normalizeTag,
  questionFormOf,
  splitTags,
  toQuestionInput,
  validateQuestionForm,
} from "@/features/content/question-form";
import { parseItemDetail } from "@/features/content/schemas";
import { QUIZ_ERROR_CODES, startAttempt, submitAttempt, updateQuiz } from "@/features/quiz/api";
import { quizErrorMessage, quizTitle } from "@/features/quiz/labels";
import { emptyQuizForm, toQuizInput, validateQuizForm } from "@/features/quiz/quiz-form";
import { parseAttempt, parseQuiz } from "@/features/quiz/schemas";
import type { ApiClient } from "@/lib/api/client";
import { ApiError, CLIENT_ERROR_CODES } from "@/lib/api/errors";
import { hasContentOrQuizAccess, PERMISSIONS } from "@/lib/auth/permissions";

import bnContent from "../../messages/bn/content.json";
import enContent from "../../messages/en/content.json";
import bnQuiz from "../../messages/bn/quiz.json";
import enQuiz from "../../messages/en/quiz.json";
import bnRoles from "../../messages/bn/roles.json";
import enRoles from "../../messages/en/roles.json";

/** L4 questions and L5 quizzes without a browser: the form checks mirror the API, bodies carry exactly their fields. */

const LANGUAGES = ["bn", "en"];

function filledQuestion() {
  const form = emptyQuestionForm(LANGUAGES);
  form.languages.bn = { label: " প্রশ্ন ১ ", stem: "২ + ২ = ?", explanation: "" };
  form.options[0]!.texts.bn = "৪";
  form.options[1]!.texts.bn = "৫";
  form.tags = "Arithmetic,  Basic   Sums ";
  return form;
}

test("A complete question passes and becomes the API's body (normalized, empty languages left out)", () => {
  const form = filledQuestion();
  expect(validateQuestionForm(form, LANGUAGES, "bn")).toEqual({});
  expect(toQuestionInput(form, LANGUAGES)).toEqual({
    translations: [{ languageCode: "bn", title: "প্রশ্ন ১", body: "২ + ২ = ?" }],
    difficulty: "Medium",
    tags: ["arithmetic", "basic sums"],
    options: [
      { isCorrect: true, texts: [{ languageCode: "bn", text: "৪" }] },
      { isCorrect: false, texts: [{ languageCode: "bn", text: "৫" }] },
    ],
    explanations: [],
  });
});

test("The question form refuses what the API refuses", () => {
  const noKey = filledQuestion();
  noKey.options = noKey.options.map((option) => ({ ...option, isCorrect: false }));
  expect(validateQuestionForm(noKey, LANGUAGES, "bn").options).toBe("correctRequired");

  const one = filledQuestion();
  one.options = one.options.slice(0, 1);
  expect(validateQuestionForm(one, LANGUAGES, "bn").options).toBe("optionCount");

  const missing = filledQuestion();
  missing.options[1]!.texts.bn = "  ";
  expect(validateQuestionForm(missing, LANGUAGES, "bn")["options.1.bn"]).toBe("optionTextRequired");

  const blank = emptyQuestionForm(LANGUAGES);
  expect(validateQuestionForm(blank, LANGUAGES, "bn")["languages.bn.label"]).toBe(
    "defaultLanguageRequired",
  );
  expect(validateQuestionForm(blank, LANGUAGES, "bn")["languages.en.label"]).toBeUndefined();

  const half = filledQuestion();
  half.languages.en = { label: "Q1", stem: "", explanation: "" };
  expect(validateQuestionForm(half, LANGUAGES, "bn")["languages.en.stem"]).toBe("stemRequired");

  const tags = filledQuestion();
  tags.tags = "algebra, Algebra";
  expect(validateQuestionForm(tags, LANGUAGES, "bn").tags).toBe("tagsInvalid");
  tags.tags = Array.from({ length: 11 }, (_, index) => `t${index}`).join(",");
  expect(validateQuestionForm(tags, LANGUAGES, "bn").tags).toBe("tagsTooMany");

  const long = filledQuestion();
  long.options[0]!.texts.en = "x".repeat(1001);
  expect(validateQuestionForm(long, LANGUAGES, "bn")["options.0.en"]).toBe("optionTextTooLong");
});

test("Tags normalize as the API stores them", () => {
  expect(normalizeTag("  Linear   Equations ")).toBe("linear equations");
  expect(normalizeTag("বীজগণিত")).toBe("বীজগণিত");
  expect(normalizeTag("-leading")).toBeUndefined();
  expect(normalizeTag("under_score")).toBeUndefined();
  expect(normalizeTag("a".repeat(41))).toBeUndefined();
  expect(splitTags(" a, ,b ,")).toEqual(["a", "b"]);
});

test("An existing version fills the editor in option order", () => {
  const form = questionFormOf(
    {
      translations: [{ languageCode: "en", title: "Label", body: "Stem" }],
      question: {
        difficulty: "Hard",
        tags: ["x"],
        options: [
          {
            id: "b",
            position: 2,
            isCorrect: true,
            texts: [{ languageCode: "en", text: "Second" }],
          },
          {
            id: "a",
            position: 1,
            isCorrect: false,
            texts: [{ languageCode: "en", text: "First" }],
          },
        ],
        explanations: [{ languageCode: "en", text: "Why" }],
      },
    },
    LANGUAGES,
  );
  expect(form.difficulty).toBe("Hard");
  expect(form.options.map((option) => [option.texts.en, option.isCorrect])).toEqual([
    ["First", false],
    ["Second", true],
  ]);
  expect(form.languages.en).toEqual({ label: "Label", stem: "Stem", explanation: "Why" });
  expect(form.languages.bn).toEqual({ label: "", stem: "", explanation: "" });
});

test("Question and quiz requests carry exactly their contract fields", async () => {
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
  const input = { ...toQuestionInput(filledQuestion(), LANGUAGES), extra: "dropped" } as ReturnType<
    typeof toQuestionInput
  >;

  await expect(
    createQuestion(client, { ...input, anchorKind: "Class", anchorId: "c" }),
  ).rejects.toThrow();
  await expect(saveQuestionDraft(client, "i/1", "v", { ...input, version: "7" })).rejects.toThrow();
  await expect(
    updateQuiz(client, "q", {
      version: "3",
      translations: [{ languageCode: "bn", title: "T", description: null }],
      rules: [{ difficulty: null, questionCount: 2 }],
    }),
  ).rejects.toThrow();
  await expect(startAttempt(client, "quiz 1")).rejects.toThrow();
  await expect(submitAttempt(client, "a", [{ position: 1, optionIds: ["o"] }])).rejects.toThrow();

  expect(calls.map((call) => `${call.method} ${call.path}`)).toEqual([
    "POST /api/v1/content/questions",
    "PUT /api/v1/content/questions/i%2F1/versions/v",
    "PUT /api/v1/quizzes/q",
    "POST /api/v1/me/quizzes/quiz%201/attempts",
    "POST /api/v1/me/quiz-attempts/a/submit",
  ]);
  expect(Object.keys(calls[0]!.body as object).sort()).toEqual(
    [
      "anchorId",
      "anchorKind",
      "difficulty",
      "explanations",
      "options",
      "tags",
      "translations",
    ].sort(),
  );
  expect(Object.keys(calls[1]!.body as object).sort()).toEqual(
    ["difficulty", "explanations", "options", "tags", "translations", "version"].sort(),
  );
  expect(calls[2]!.body).toEqual({
    version: "3",
    translations: [{ languageCode: "bn", title: "T", description: null }],
    rules: [{ difficulty: null, questionCount: 2 }],
  });
  expect(calls[3]!.body).toBeUndefined();
  expect(calls[4]!.body).toEqual({ answers: [{ position: 1, optionIds: ["o"] }] });
});

test("The quiz form mirrors the API's rules", () => {
  const form = emptyQuizForm(LANGUAGES);
  expect(validateQuizForm(form, LANGUAGES, "bn")["texts.bn.title"]).toBe("defaultLanguageRequired");
  form.texts.bn = { title: " অনুশীলন ", description: "" };
  expect(validateQuizForm(form, LANGUAGES, "bn")).toEqual({});
  expect(toQuizInput(form, LANGUAGES)).toEqual({
    translations: [{ languageCode: "bn", title: "অনুশীলন", description: null }],
    rules: [{ difficulty: null, questionCount: 10 }],
  });
  form.rules = [{ difficulty: "Hard", questionCount: "0" }];
  expect(validateQuizForm(form, LANGUAGES, "bn")["rules.0"]).toBe("ruleCount");
  form.rules = [
    { difficulty: "", questionCount: "50" },
    { difficulty: "Easy", questionCount: "50" },
    { difficulty: "Hard", questionCount: "1" },
  ];
  expect(validateQuizForm(form, LANGUAGES, "bn").rules).toBe("totalTooLarge");
  form.rules = [];
  expect(validateQuizForm(form, LANGUAGES, "bn").rules).toBe("rulesCount");
  form.rules = [{ difficulty: "", questionCount: "2" }];
  form.texts.en = { title: "", description: "Only a description" };
  expect(validateQuizForm(form, LANGUAGES, "bn")["texts.en.title"]).toBe("titleRequired");
});

test("Answers are parsed strictly; an attempt in progress carries no key", () => {
  const question = {
    position: 1,
    stem: "?",
    language: "bn",
    isFallback: false,
    selectMultiple: false,
    options: [{ id: "o1", text: "A" }],
    selectedOptionIds: null,
    isCorrect: null,
    correctOptionIds: null,
    explanation: null,
  };
  const attempt = parseAttempt({
    id: "a",
    quizId: "q",
    quizTitle: "Q",
    status: "InProgress",
    startedAt: "2026-12-14T00:00:00Z",
    submittedAt: null,
    questionCount: 1,
    correctCount: null,
    questions: [question],
  });
  expect(attempt.questions[0]!.correctOptionIds).toBeNull();
  expect(() => parseAttempt({ ...attempt, status: "Graded" })).toThrow(ApiError);
  try {
    parseQuiz({ id: "q" });
    throw new Error("parsed");
  } catch (error) {
    expect((error as ApiError).code).toBe(CLIENT_ERROR_CODES.invalidResponse);
  }

  const item = {
    id: "i",
    contentType: "McqQuestion",
    anchorKind: "Class",
    anchorId: "c",
    classId: "c",
    status: "Active",
    publishedVersionId: null,
    isPreview: false,
    title: "Q",
    titleLanguage: "bn",
    createdAt: "2026-12-14T00:00:00Z",
    version: "1",
  };
  expect(parseItemDetail({ item, versions: [] }).item.contentType).toBe("McqQuestion");
  expect(() => parseItemDetail({ item: { ...item, contentType: "Video" }, versions: [] })).toThrow(
    ApiError,
  );
});

test("Every question and quiz text exists in Bangla and English", () => {
  for (const catalog of [enContent, bnContent]) {
    for (const code of CONTENT_ERROR_CODES)
      expect(
        (catalog.errors as Record<string, string>)[contentMessageKey(code)],
        code,
      ).toBeTruthy();
    expect(catalog.difficulties.Hard).toBeTruthy();
    expect(catalog.contentTypes.McqQuestion).toBeTruthy();
  }
  for (const catalog of [enQuiz, bnQuiz])
    for (const code of QUIZ_ERROR_CODES)
      expect(
        (catalog.errors as Record<string, string>)[code.replace(/[^A-Za-z0-9]/g, "_")],
        code,
      ).toBeTruthy();
  for (const roles of [enRoles, bnRoles]) {
    expect((roles.groups as Record<string, string>).quiz).toBeTruthy();
    expect(
      (roles.permissions as Record<string, { label: string }>).quiz_manage?.label,
    ).toBeTruthy();
  }
  const message = quizErrorMessage(
    new ApiError({ status: 422, code: "assessment.quiz.not_enough_questions", title: "x" }),
    (key) => key,
    () => "generic",
  );
  expect(message).toBe("errors.assessment_quiz_not_enough_questions");
});

test("quiz.manage alone opens the content pages; a title falls back to the default language", () => {
  expect(PERMISSIONS.quizManage).toBe("quiz.manage");
  expect(hasContentOrQuizAccess({ permissions: ["quiz.manage"] })).toBe(true);
  expect(hasContentOrQuizAccess({ permissions: ["academic.manage"] })).toBe(false);
  expect(
    quizTitle(
      [
        { languageCode: "bn", title: "বাংলা" },
        { languageCode: "en", title: "English" },
      ],
      ["en", "bn"],
    ),
  ).toEqual({ title: "English", language: "en" });
  expect(quizTitle([{ languageCode: "bn", title: "বাংলা" }], ["en", "bn"])).toEqual({
    title: "বাংলা",
    language: "bn",
  });
});
