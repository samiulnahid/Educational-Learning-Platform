import { expect, test } from "@playwright/test";

import {
  CONTENT_ERROR_CODES,
  CONTENT_TYPES,
  createCqQuestion,
  saveCqQuestionDraft,
} from "@/features/content/api";
import {
  cqFormOf,
  cqMissingModelAnswers,
  emptyCqForm,
  emptyCqPart,
  MAX_PARTS,
  parseMarks,
  toCqInput,
  totalMarksOf,
  validateCqForm,
} from "@/features/content/cq-question-form";
import { contentMessageKey } from "@/features/content/labels";
import { parseItemDetail } from "@/features/content/schemas";
import type { ApiClient } from "@/lib/api/client";
import { ApiError } from "@/lib/api/errors";

import bnContent from "../../messages/bn/content.json";
import enContent from "../../messages/en/content.json";

/** L6.2 CQs without a browser: the form check mirrors the API (L6-D11), bodies carry exactly their contract fields. */

const LANGUAGES = ["bn", "en"];

function filledCq() {
  const form = emptyCqForm(LANGUAGES);
  form.languages.bn = { label: " সৃজনশীল ১ ", stem: "একটি অনুচ্ছেদ।" };
  form.parts[0] = {
    ...emptyCqPart(LANGUAGES),
    marks: "2",
    prompts: { bn: " জ্ঞান প্রশ্ন ", en: "" },
    modelAnswers: { bn: "উত্তর", en: "" },
  };
  form.parts.push({ ...emptyCqPart(LANGUAGES), marks: "3", prompts: { bn: "অনুধাবন", en: "" } });
  form.tags = "Algebra,  Chapter   One ";
  return form;
}

test("A complete CQ passes and becomes the API's body (normalized, empty texts left out)", () => {
  const form = filledCq();
  expect(validateCqForm(form, LANGUAGES, "bn")).toEqual({});
  expect(totalMarksOf(form)).toBe(5);
  expect(toCqInput(form, LANGUAGES)).toEqual({
    translations: [{ languageCode: "bn", title: "সৃজনশীল ১", body: "একটি অনুচ্ছেদ।" }],
    difficulty: "Medium",
    tags: ["algebra", "chapter one"],
    parts: [
      {
        marks: 2,
        prompts: [{ languageCode: "bn", text: "জ্ঞান প্রশ্ন" }],
        modelAnswers: [{ languageCode: "bn", text: "উত্তর" }],
        markingGuides: [],
      },
      // A Draft may be saved before its model answers are written; submitting needs them.
      {
        marks: 3,
        prompts: [{ languageCode: "bn", text: "অনুধাবন" }],
        modelAnswers: [],
        markingGuides: [],
      },
    ],
  });
});

test("The CQ form refuses what the API refuses (L6-D11 limits)", () => {
  const check = (change: (form: ReturnType<typeof filledCq>) => void) => {
    const form = filledCq();
    change(form);
    return validateCqForm(form, LANGUAGES, "bn");
  };
  expect(check((form) => (form.parts = [])).parts).toBe("partCount");
  expect(
    check((form) => (form.parts = Array.from({ length: MAX_PARTS + 1 }, () => form.parts[0]!)))
      .parts,
  ).toBe("partCount");
  expect(
    check((form) => (form.parts = Array.from({ length: MAX_PARTS }, () => form.parts[0]!))),
  ).toEqual({});
  for (const marks of ["0", "21", "1.5", "", "-1", "abc", "100"])
    expect(check((form) => (form.parts[0]!.marks = marks))["parts.0.marks"], marks).toBe(
      "marksInvalid",
    );
  for (const marks of ["1", "20", " 7 "])
    expect(check((form) => (form.parts[0]!.marks = marks))["parts.0.marks"], marks).toBeUndefined();
  expect(check((form) => (form.parts[1]!.prompts.bn = "  "))["parts.1.prompts.bn"]).toBe(
    "promptRequired",
  );
  // The other language's prompt is optional.
  expect(check((form) => (form.parts[1]!.prompts.en = ""))["parts.1.prompts.en"]).toBeUndefined();
  expect(
    check((form) => (form.parts[0]!.prompts.en = "x".repeat(2001)))["parts.0.prompts.en"],
  ).toBe("promptTooLong");
  expect(check((form) => (form.parts[0]!.prompts.en = "x".repeat(2000)))).toEqual({});
  expect(
    check((form) => (form.parts[0]!.modelAnswers.bn = "x".repeat(10_001)))[
      "parts.0.modelAnswers.bn"
    ],
  ).toBe("modelAnswerTooLong");
  expect(check((form) => (form.parts[0]!.modelAnswers.bn = "x".repeat(10_000)))).toEqual({});
  expect(
    check((form) => (form.parts[0]!.markingGuides.en = "x".repeat(5001)))[
      "parts.0.markingGuides.en"
    ],
  ).toBe("markingGuideTooLong");
  expect(check((form) => (form.parts[0]!.markingGuides.en = "x".repeat(5000)))).toEqual({});
  expect(check((form) => (form.languages.bn = { label: "", stem: "" }))["languages.bn.label"]).toBe(
    "defaultLanguageRequired",
  );
  expect(check((form) => (form.languages.en = { label: "L", stem: "" }))["languages.en.stem"]).toBe(
    "stemRequired",
  );
  expect(check((form) => (form.tags = "a, A")).tags).toBe("tagsInvalid");
  expect(check((form) => (form.tags = "a,b,c,d,e,f,g,h,i,j,k")).tags).toBe("tagsTooMany");
});

test("Marks are whole numbers from 1 to 20", () => {
  expect([1, 20].map((marks) => parseMarks(String(marks)))).toEqual([1, 20]);
  expect(["0", "21", "2.0", "1e1", "+3"].map(parseMarks)).toEqual([
    undefined,
    undefined,
    undefined,
    undefined,
    undefined,
  ]);
});

test("An existing version fills the editor in part order; missing model answers are counted", () => {
  const detail = parseItemDetail({
    item: {
      id: "i",
      contentType: "CqQuestion",
      anchorKind: "Class",
      anchorId: "c",
      classId: "c",
      status: "Active",
      publishedVersionId: null,
      isPreview: false,
      title: "CQ",
      titleLanguage: "bn",
      createdAt: "2026-12-15T00:00:00Z",
      version: "1",
    },
    versions: [
      {
        id: "v",
        number: 1,
        state: "Draft",
        authorId: "a",
        createdAt: "2026-12-15T00:00:00Z",
        languages: ["bn"],
        translations: [{ languageCode: "bn", title: "CQ", body: "উদ্দীপক" }],
        decisions: [],
        version: "9",
        cqQuestion: {
          difficulty: "Hard",
          tags: ["algebra"],
          totalMarks: 7,
          parts: [
            {
              id: "p2",
              position: 2,
              marks: 4,
              prompts: [{ languageCode: "bn", text: "দ্বিতীয়" }],
              modelAnswers: [],
              markingGuides: [],
            },
            {
              id: "p1",
              position: 1,
              marks: 3,
              prompts: [{ languageCode: "bn", text: "প্রথম" }],
              modelAnswers: [{ languageCode: "bn", text: "উত্তর" }],
              markingGuides: [{ languageCode: "en", text: "Guide" }],
            },
          ],
        },
      },
    ],
  });
  const version = detail.versions[0]!;
  expect(detail.item.contentType).toBe("CqQuestion");
  const form = cqFormOf(version, LANGUAGES);
  expect(form.difficulty).toBe("Hard");
  expect(form.tags).toBe("algebra");
  expect(form.languages.bn).toEqual({ label: "CQ", stem: "উদ্দীপক" });
  expect(form.parts.map((part) => [part.marks, part.prompts.bn])).toEqual([
    ["3", "প্রথম"],
    ["4", "দ্বিতীয়"],
  ]);
  expect(form.parts[0]!.markingGuides).toEqual({ bn: "", en: "Guide" });
  expect(cqMissingModelAnswers(version.cqQuestion, "bn")).toBe(1);
  expect(cqMissingModelAnswers(version.cqQuestion, "en")).toBe(2);
  // A version without a CQ (e.g. a TextNote) opens an empty form.
  expect(cqFormOf({ translations: [], cqQuestion: null }, LANGUAGES)).toEqual(
    emptyCqForm(LANGUAGES),
  );
});

test("CQ requests carry exactly their contract fields, ids only in the path", async () => {
  const calls: { method: string; path: string; body?: unknown }[] = [];
  const record =
    (method: string) =>
    async (path: string, body?: unknown): Promise<unknown> => {
      calls.push({ method, path, body });
      throw new ApiError({ status: 499, code: "stop", title: "stop" });
    };
  const client = { post: record("POST"), put: record("PUT") } as unknown as ApiClient;
  const input = toCqInput(filledCq(), LANGUAGES);
  const extra = { extra: "dropped", itemId: "i", id: "x" };
  const parts = input.parts.map((part) => ({
    ...part,
    ...extra,
    prompts: part.prompts.map((text) => ({ ...text, ...extra })),
  }));

  await expect(
    createCqQuestion(client, {
      ...input,
      ...extra,
      parts,
      anchorKind: "Class",
      anchorId: "c",
    } as never),
  ).rejects.toThrow();
  await expect(
    saveCqQuestionDraft(client, "i/1", "v", { ...input, ...extra, parts, version: "7" } as never),
  ).rejects.toThrow();

  expect(calls.map((call) => `${call.method} ${call.path}`)).toEqual([
    "POST /api/v1/content/cq-questions",
    "PUT /api/v1/content/cq-questions/i%2F1/versions/v",
  ]);
  expect(calls[0]!.body).toStrictEqual({ anchorKind: "Class", anchorId: "c", ...input });
  expect(calls[1]!.body).toStrictEqual({ version: "7", ...input });
  for (const call of calls) {
    for (const part of (call.body as { parts: Record<string, unknown>[] }).parts) {
      expect(Object.keys(part).sort()).toEqual(
        ["markingGuides", "marks", "modelAnswers", "prompts"].sort(),
      );
      for (const text of part.prompts as Record<string, unknown>[])
        expect(Object.keys(text).sort()).toEqual(["languageCode", "text"]);
    }
  }
});

test("Every CQ text exists in Bangla and English", () => {
  expect(CONTENT_TYPES).toContain("CqQuestion");
  for (const catalog of [enContent, bnContent]) {
    expect(
      (catalog.errors as Record<string, string>)[
        contentMessageKey("content.cq_question.incomplete")
      ],
    ).toBeTruthy();
    for (const code of CONTENT_ERROR_CODES)
      expect(
        (catalog.errors as Record<string, string>)[contentMessageKey(code)],
        code,
      ).toBeTruthy();
    expect(catalog.contentTypes.CqQuestion).toBeTruthy();
    expect(catalog.item.cqDescription).toBeTruthy();
    expect(catalog.anchor.newCq).toBeTruthy();
    expect(Object.keys(catalog.cq).length).toBeGreaterThan(10);
    expect(Object.keys(catalog.cqValidation).sort()).toEqual(
      [
        "labelRequired",
        "labelTooLong",
        "stemRequired",
        "stemTooLong",
        "defaultLanguageRequired",
        "partCount",
        "marksInvalid",
        "promptRequired",
        "promptTooLong",
        "modelAnswerTooLong",
        "markingGuideTooLong",
        "tagsInvalid",
        "tagsTooMany",
      ].sort(),
    );
  }
});
