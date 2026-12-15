import type { CqQuestionInput, QuestionDifficulty } from "@/features/content/api";
import { MAX_TAGS, normalizeTag, splitTags } from "@/features/content/question-form";
import {
  BODY_MAX_LENGTH,
  type ContentVersion,
  type CqQuestion,
  normalized,
  TITLE_MAX_LENGTH,
} from "@/features/content/schemas";

/**
 * The CQ form (L6.2, decision L6-D11), as plain data with a pure check that mirrors the API's request rules
 * (CqQuestionRequestValidators.cs, CqRules): 1–10 sub-questions, each with whole marks from 1 to 20, a prompt (up to
 * 2,000 characters), a model answer (up to 10,000) and an optional marking guide (up to 5,000) per language; the
 * difficulty and tags as for an MCQ. The editor asks for every prompt in the platform default language; a Draft may be
 * saved before its model answers are written, and submitting needs one per sub-question in the platform default
 * language (the API and the database refuse the submission otherwise). The API stays the authority.
 */

export const MIN_PARTS = 1;
export const MAX_PARTS = 10;
export const MIN_MARKS = 1;
export const MAX_MARKS = 20;
export const PROMPT_MAX_LENGTH = 2000;
export const MODEL_ANSWER_MAX_LENGTH = 10_000;
export const MARKING_GUIDE_MAX_LENGTH = 5000;

export type CqPartTextField = "prompts" | "modelAnswers" | "markingGuides";

export type CqPartValues = {
  marks: string;
  prompts: Record<string, string>;
  modelAnswers: Record<string, string>;
  markingGuides: Record<string, string>;
};

export type CqFormValues = {
  difficulty: QuestionDifficulty;
  tags: string;
  languages: Record<string, { label: string; stem: string }>;
  parts: CqPartValues[];
};

export type CqValidationKey =
  | "labelRequired"
  | "labelTooLong"
  | "stemRequired"
  | "stemTooLong"
  | "defaultLanguageRequired"
  | "partCount"
  | "marksInvalid"
  | "promptRequired"
  | "promptTooLong"
  | "modelAnswerTooLong"
  | "markingGuideTooLong"
  | "tagsInvalid"
  | "tagsTooMany";

/** Error keys by field path: `languages.<code>.label|stem`, `parts`, `parts.<i>.marks`, `parts.<i>.<field>.<code>`, `tags`. */
export type CqFormErrors = Record<string, CqValidationKey>;

const MAX_LENGTHS: Record<CqPartTextField, number> = {
  prompts: PROMPT_MAX_LENGTH,
  modelAnswers: MODEL_ANSWER_MAX_LENGTH,
  markingGuides: MARKING_GUIDE_MAX_LENGTH,
};

const TOO_LONG: Record<CqPartTextField, CqValidationKey> = {
  prompts: "promptTooLong",
  modelAnswers: "modelAnswerTooLong",
  markingGuides: "markingGuideTooLong",
};

const blankTexts = (languages: readonly string[]) =>
  Object.fromEntries(languages.map((language) => [language, ""]));

export function emptyCqPart(languages: readonly string[]): CqPartValues {
  return {
    marks: "1",
    prompts: blankTexts(languages),
    modelAnswers: blankTexts(languages),
    markingGuides: blankTexts(languages),
  };
}

export function emptyCqForm(languages: readonly string[]): CqFormValues {
  return {
    difficulty: "Medium",
    tags: "",
    languages: Object.fromEntries(languages.map((language) => [language, { label: "", stem: "" }])),
    parts: [emptyCqPart(languages)],
  };
}

/** Whole marks from 1 to 20, or `undefined`. */
export function parseMarks(value: string): number | undefined {
  const text = value.trim();
  if (!/^\d{1,2}$/.test(text)) return undefined;
  const marks = Number(text);
  return marks >= MIN_MARKS && marks <= MAX_MARKS ? marks : undefined;
}

/** The sum of the valid marks of the form (shown while editing). */
export const totalMarksOf = (values: Pick<CqFormValues, "parts">) =>
  values.parts.reduce((total, part) => total + (parseMarks(part.marks) ?? 0), 0);

/** The form for an existing version (its translations and CQ). */
export function cqFormOf(
  version: Pick<ContentVersion, "translations"> & { cqQuestion?: CqQuestion | null },
  languages: readonly string[],
): CqFormValues {
  const cq = version.cqQuestion;
  if (!cq) return emptyCqForm(languages);
  const textsOf = (texts: readonly { languageCode: string; text: string }[]) =>
    Object.fromEntries(
      languages.map((language) => [
        language,
        texts.find((text) => text.languageCode === language)?.text ?? "",
      ]),
    );
  return {
    difficulty: cq.difficulty,
    tags: cq.tags.join(", "),
    languages: Object.fromEntries(
      languages.map((language) => {
        const translation = version.translations?.find((item) => item.languageCode === language);
        return [language, { label: translation?.title ?? "", stem: translation?.body ?? "" }];
      }),
    ),
    parts: [...cq.parts]
      .sort((a, b) => a.position - b.position)
      .map((part) => ({
        marks: String(part.marks),
        prompts: textsOf(part.prompts),
        modelAnswers: textsOf(part.modelAnswers),
        markingGuides: textsOf(part.markingGuides),
      })),
  };
}

/** The problems of the form (empty when it can be sent). */
export function validateCqForm(
  values: CqFormValues,
  languages: readonly string[],
  defaultLanguage: string,
): CqFormErrors {
  const errors: CqFormErrors = {};
  for (const language of languages) {
    const entry = values.languages[language] ?? { label: "", stem: "" };
    const label = normalized(entry.label);
    const stem = normalized(entry.stem);
    const required = language === defaultLanguage;
    if (!required && label.length === 0 && stem.length === 0) continue;
    if (label.length === 0)
      errors[`languages.${language}.label`] =
        required && stem.length === 0 ? "defaultLanguageRequired" : "labelRequired";
    else if (label.length > TITLE_MAX_LENGTH)
      errors[`languages.${language}.label`] = "labelTooLong";
    if (stem.length === 0) errors[`languages.${language}.stem`] = "stemRequired";
    else if (stem.length > BODY_MAX_LENGTH) errors[`languages.${language}.stem`] = "stemTooLong";
  }

  if (values.parts.length < MIN_PARTS || values.parts.length > MAX_PARTS)
    errors.parts = "partCount";
  values.parts.forEach((part, index) => {
    if (parseMarks(part.marks) === undefined) errors[`parts.${index}.marks`] = "marksInvalid";
    for (const field of ["prompts", "modelAnswers", "markingGuides"] as const) {
      for (const language of languages) {
        const text = normalized(part[field][language] ?? "");
        if (text.length === 0 && field === "prompts" && language === defaultLanguage)
          errors[`parts.${index}.${field}.${language}`] = "promptRequired";
        else if (text.length > MAX_LENGTHS[field])
          errors[`parts.${index}.${field}.${language}`] = TOO_LONG[field];
      }
    }
  });

  const tags = splitTags(values.tags);
  const normalizedTags = tags.map(normalizeTag);
  if (tags.length > MAX_TAGS) errors.tags = "tagsTooMany";
  else if (
    normalizedTags.some((tag) => tag === undefined) ||
    new Set(normalizedTags).size !== normalizedTags.length
  )
    errors.tags = "tagsInvalid";
  return errors;
}

/** The request body parts of a valid form, normalized as the API normalizes them; empty texts are left out. */
export function toCqInput(values: CqFormValues, languages: readonly string[]): CqQuestionInput {
  const present = (text: string) => normalized(text).length > 0;
  const textsOf = (texts: Record<string, string>) =>
    languages.flatMap((languageCode) =>
      present(texts[languageCode] ?? "")
        ? [{ languageCode, text: normalized(texts[languageCode] ?? "") }]
        : [],
    );
  return {
    translations: languages.flatMap((languageCode) => {
      const entry = values.languages[languageCode];
      return entry && present(entry.label) && present(entry.stem)
        ? [{ languageCode, title: normalized(entry.label), body: normalized(entry.stem) }]
        : [];
    }),
    difficulty: values.difficulty,
    tags: splitTags(values.tags).map((tag) => normalizeTag(tag) ?? tag),
    parts: values.parts.map((part) => ({
      marks: parseMarks(part.marks) ?? 0,
      prompts: textsOf(part.prompts),
      modelAnswers: textsOf(part.modelAnswers),
      markingGuides: textsOf(part.markingGuides),
    })),
  };
}

/** Whether a version's CQ can be submitted: every sub-question has a model answer in the required language. */
export function cqMissingModelAnswers(cq: CqQuestion | null | undefined, language: string): number {
  if (!cq) return 0;
  return cq.parts.filter(
    (part) => !part.modelAnswers.some((answer) => answer.languageCode === language),
  ).length;
}
