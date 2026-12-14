import type { QuestionDifficulty } from "@/features/content/api";
import { normalized } from "@/features/content/schemas";
import type { QuizRuleInput, QuizTextInput } from "@/features/quiz/api";
import {
  QUIZ_DESCRIPTION_MAX_LENGTH,
  QUIZ_MAX_QUESTIONS,
  QUIZ_MAX_QUESTIONS_PER_RULE,
  QUIZ_MAX_RULES,
  QUIZ_TITLE_MAX_LENGTH,
  type Quiz,
} from "@/features/quiz/schemas";

/**
 * The quiz form (L5) as plain data with a pure check mirroring the API (AssessmentRequestValidators.cs): a title per
 * language (the platform default language is needed to publish, so the form asks for it), an optional description,
 * 1–10 rules of 1–50 questions each (an optional difficulty), at most 100 questions in all.
 */

export type QuizFormValues = {
  texts: Record<string, { title: string; description: string }>;
  rules: { difficulty: QuestionDifficulty | ""; questionCount: string }[];
};

export type QuizValidationKey =
  | "titleRequired"
  | "titleTooLong"
  | "descriptionTooLong"
  | "defaultLanguageRequired"
  | "rulesCount"
  | "ruleCount"
  | "totalTooLarge";

export type QuizFormErrors = Record<string, QuizValidationKey>;

export function emptyQuizForm(languages: readonly string[]): QuizFormValues {
  return {
    texts: Object.fromEntries(
      languages.map((language) => [language, { title: "", description: "" }]),
    ),
    rules: [{ difficulty: "", questionCount: "10" }],
  };
}

export function quizFormOf(quiz: Quiz, languages: readonly string[]): QuizFormValues {
  return {
    texts: Object.fromEntries(
      languages.map((language) => {
        const text = quiz.translations.find((item) => item.languageCode === language);
        return [language, { title: text?.title ?? "", description: text?.description ?? "" }];
      }),
    ),
    rules: quiz.rules.map((rule) => ({
      difficulty: rule.difficulty ?? "",
      questionCount: String(rule.questionCount),
    })),
  };
}

const count = (value: string) => (/^\d{1,3}$/.test(value.trim()) ? Number(value.trim()) : NaN);

export function validateQuizForm(
  values: QuizFormValues,
  languages: readonly string[],
  defaultLanguage: string,
): QuizFormErrors {
  const errors: QuizFormErrors = {};
  for (const language of languages) {
    const entry = values.texts[language] ?? { title: "", description: "" };
    const title = normalized(entry.title);
    const description = normalized(entry.description);
    if (title.length === 0) {
      if (language === defaultLanguage)
        errors[`texts.${language}.title`] = "defaultLanguageRequired";
      else if (description.length > 0) errors[`texts.${language}.title`] = "titleRequired";
    } else if (title.length > QUIZ_TITLE_MAX_LENGTH)
      errors[`texts.${language}.title`] = "titleTooLong";
    if (description.length > QUIZ_DESCRIPTION_MAX_LENGTH)
      errors[`texts.${language}.description`] = "descriptionTooLong";
  }
  if (values.rules.length < 1 || values.rules.length > QUIZ_MAX_RULES) errors.rules = "rulesCount";
  let total = 0;
  values.rules.forEach((rule, index) => {
    const value = count(rule.questionCount);
    if (!(value >= 1 && value <= QUIZ_MAX_QUESTIONS_PER_RULE))
      errors[`rules.${index}`] = "ruleCount";
    else total += value;
  });
  if (!errors.rules && total > QUIZ_MAX_QUESTIONS) errors.rules = "totalTooLarge";
  return errors;
}

export function toQuizInput(
  values: QuizFormValues,
  languages: readonly string[],
): { translations: QuizTextInput[]; rules: QuizRuleInput[] } {
  return {
    translations: languages.flatMap((languageCode) => {
      const entry = values.texts[languageCode];
      if (!entry || normalized(entry.title).length === 0) return [];
      const description = normalized(entry.description);
      return [
        {
          languageCode,
          title: normalized(entry.title),
          description: description.length > 0 ? description : null,
        },
      ];
    }),
    rules: values.rules.map((rule) => ({
      difficulty: rule.difficulty === "" ? null : rule.difficulty,
      questionCount: count(rule.questionCount),
    })),
  };
}
