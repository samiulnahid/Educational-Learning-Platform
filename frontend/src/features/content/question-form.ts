import type { McqQuestion } from "@/features/content/schemas";
import {
  BODY_MAX_LENGTH,
  normalized,
  TITLE_MAX_LENGTH,
  type ContentVersion,
} from "@/features/content/schemas";
import type { QuestionDifficulty, QuestionInput } from "@/features/content/api";

/**
 * The MCQ question form (L4), as plain data with a pure check that mirrors the API's request rules
 * (QuestionRequestValidators.cs, QuestionRules): 2–8 options with at least one correct (single or multiple), option
 * texts up to 1,000 and explanations up to 5,000 characters, up to 10 distinct tags of letters, digits, spaces and
 * hyphens (up to 40 characters). The editor also asks for every text in the platform default language, which submitting
 * needs. The API stays the authority.
 */

export const MIN_OPTIONS = 2;
export const MAX_OPTIONS = 8;
export const OPTION_TEXT_MAX_LENGTH = 1000;
export const EXPLANATION_MAX_LENGTH = 5000;
export const MAX_TAGS = 10;
export const TAG_MAX_LENGTH = 40;

export type QuestionLanguageValues = { label: string; stem: string; explanation: string };
export type QuestionOptionValues = { isCorrect: boolean; texts: Record<string, string> };
export type QuestionFormValues = {
  difficulty: QuestionDifficulty;
  tags: string;
  languages: Record<string, QuestionLanguageValues>;
  options: QuestionOptionValues[];
};

export type QuestionValidationKey =
  | "labelRequired"
  | "labelTooLong"
  | "stemRequired"
  | "stemTooLong"
  | "defaultLanguageRequired"
  | "optionTextRequired"
  | "optionTextTooLong"
  | "optionCount"
  | "correctRequired"
  | "explanationTooLong"
  | "tagsInvalid"
  | "tagsTooMany";

/** Error keys by field path: `languages.<code>.label|stem|explanation`, `options.<i>.<code>`, `options`, `tags`. */
export type QuestionFormErrors = Record<string, QuestionValidationKey>;

const TAG_PATTERN = /^[\p{L}\p{M}\p{N}][\p{L}\p{M}\p{N} -]*$/u;

/** A tag as the API stores it (trimmed, NFC, lower case, inner whitespace collapsed), or `undefined` when invalid. */
export function normalizeTag(tag: string): string | undefined {
  const value = normalized(tag).toLowerCase().replace(/\s+/g, " ");
  return value.length > 0 && value.length <= TAG_MAX_LENGTH && TAG_PATTERN.test(value)
    ? value
    : undefined;
}

/** The tags of the comma-separated field; empty entries are ignored. */
export function splitTags(value: string): string[] {
  return value
    .split(",")
    .map((tag) => tag.trim())
    .filter((tag) => tag.length > 0);
}

export function emptyQuestionForm(languages: readonly string[]): QuestionFormValues {
  const blank = () => Object.fromEntries(languages.map((language) => [language, ""]));
  return {
    difficulty: "Medium",
    tags: "",
    languages: Object.fromEntries(
      languages.map((language) => [language, { label: "", stem: "", explanation: "" }]),
    ),
    options: [
      { isCorrect: true, texts: blank() },
      { isCorrect: false, texts: blank() },
    ],
  };
}

/** The form for an existing version (its translations and question). */
export function questionFormOf(
  version: Pick<ContentVersion, "translations"> & { question?: McqQuestion | null },
  languages: readonly string[],
): QuestionFormValues {
  const question = version.question;
  const textOf = (texts: readonly { languageCode: string; text: string }[], language: string) =>
    texts.find((text) => text.languageCode === language)?.text ?? "";
  if (!question) return emptyQuestionForm(languages);
  return {
    difficulty: question.difficulty,
    tags: question.tags.join(", "),
    languages: Object.fromEntries(
      languages.map((language) => {
        const translation = version.translations?.find((item) => item.languageCode === language);
        return [
          language,
          {
            label: translation?.title ?? "",
            stem: translation?.body ?? "",
            explanation: textOf(question.explanations, language),
          },
        ];
      }),
    ),
    options: [...question.options]
      .sort((a, b) => a.position - b.position)
      .map((option) => ({
        isCorrect: option.isCorrect,
        texts: Object.fromEntries(
          languages.map((language) => [language, textOf(option.texts, language)]),
        ),
      })),
  };
}

/** The problems of the form (empty when it can be sent). */
export function validateQuestionForm(
  values: QuestionFormValues,
  languages: readonly string[],
  defaultLanguage: string,
): QuestionFormErrors {
  const errors: QuestionFormErrors = {};
  for (const language of languages) {
    const entry = values.languages[language] ?? { label: "", stem: "", explanation: "" };
    const label = normalized(entry.label);
    const stem = normalized(entry.stem);
    const required = language === defaultLanguage;
    if (!required && label.length === 0 && stem.length === 0) {
      // An optional language without a stem: its explanation and option texts are still allowed.
    } else {
      if (label.length === 0)
        errors[`languages.${language}.label`] =
          required && stem.length === 0 ? "defaultLanguageRequired" : "labelRequired";
      else if (label.length > TITLE_MAX_LENGTH)
        errors[`languages.${language}.label`] = "labelTooLong";
      if (stem.length === 0) errors[`languages.${language}.stem`] = "stemRequired";
      else if (stem.length > BODY_MAX_LENGTH) errors[`languages.${language}.stem`] = "stemTooLong";
    }
    if (normalized(entry.explanation).length > EXPLANATION_MAX_LENGTH)
      errors[`languages.${language}.explanation`] = "explanationTooLong";
  }

  if (values.options.length < MIN_OPTIONS || values.options.length > MAX_OPTIONS)
    errors.options = "optionCount";
  else if (!values.options.some((option) => option.isCorrect)) errors.options = "correctRequired";
  values.options.forEach((option, index) => {
    for (const language of languages) {
      const text = normalized(option.texts[language] ?? "");
      if (text.length === 0 && language === defaultLanguage)
        errors[`options.${index}.${language}`] = "optionTextRequired";
      else if (text.length > OPTION_TEXT_MAX_LENGTH)
        errors[`options.${index}.${language}`] = "optionTextTooLong";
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
export function toQuestionInput(
  values: QuestionFormValues,
  languages: readonly string[],
): QuestionInput {
  const present = (text: string) => normalized(text).length > 0;
  return {
    translations: languages.flatMap((languageCode) => {
      const entry = values.languages[languageCode];
      return entry && present(entry.label) && present(entry.stem)
        ? [{ languageCode, title: normalized(entry.label), body: normalized(entry.stem) }]
        : [];
    }),
    difficulty: values.difficulty,
    tags: splitTags(values.tags).map((tag) => normalizeTag(tag) ?? tag),
    options: values.options.map((option) => ({
      isCorrect: option.isCorrect,
      texts: languages.flatMap((languageCode) =>
        present(option.texts[languageCode] ?? "")
          ? [{ languageCode, text: normalized(option.texts[languageCode] ?? "") }]
          : [],
      ),
    })),
    explanations: languages.flatMap((languageCode) => {
      const text = values.languages[languageCode]?.explanation ?? "";
      return present(text) ? [{ languageCode, text: normalized(text) }] : [];
    }),
  };
}
