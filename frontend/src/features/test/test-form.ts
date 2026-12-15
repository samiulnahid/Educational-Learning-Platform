import { normalized } from "@/features/content/schemas";
import type { TestInput } from "@/features/test/api";
import {
  TEST_DESCRIPTION_MAX_LENGTH,
  TEST_MAX_ATTEMPTS,
  TEST_MAX_DURATION_MINUTES,
  TEST_MAX_QUESTIONS,
  TEST_TITLE_MAX_LENGTH,
  type Test,
} from "@/features/test/schemas";

/**
 * The test form (L6.1) as plain data with a pure check mirroring the API (TestRequestValidators.cs): a title per
 * language (the platform default language is needed to publish, so the form asks for it), an optional description,
 * 1–600 minutes per attempt, a window that opens before it closes, 1–10 attempts and 1–100 distinct questions.
 *
 * The window is entered in the viewer's own time zone (`<input type="datetime-local">`, "YYYY-MM-DDTHH:mm") and sent as
 * a UTC instant; what the API stores and compares is always that instant.
 */

export type TestFormValues = {
  texts: Record<string, { title: string; description: string }>;
  durationMinutes: string;
  opensAt: string;
  closesAt: string;
  maxAttempts: string;
  /** Question item ids in test order. */
  questionItemIds: string[];
};

export type TestValidationKey =
  | "titleRequired"
  | "titleTooLong"
  | "descriptionTooLong"
  | "defaultLanguageRequired"
  | "durationRange"
  | "attemptsRange"
  | "dateRequired"
  | "windowOrder"
  | "questionsRequired"
  | "questionsTooMany";

export type TestFormErrors = Record<string, TestValidationKey>;

const pad = (value: number) => String(value).padStart(2, "0");

/** An instant as the value of a `datetime-local` input in the viewer's time zone ("YYYY-MM-DDTHH:mm"). */
export function toLocalInput(value: Date | string): string {
  const date = new Date(value);
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(
    date.getMinutes(),
  )}`;
}

/** A `datetime-local` value (the viewer's time zone) as a UTC instant, or `undefined` when it is not a valid time. */
export function fromLocalInput(value: string): string | undefined {
  const match = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})$/.exec(value.trim());
  if (!match) return undefined;
  const [, year, month, day, hour, minute] = match.map(Number) as [number, ...number[]];
  const date = new Date(year!, month! - 1, day!, hour!, minute!, 0, 0);
  // Reject rolled-over values (31 February) and local times skipped by a daylight-saving change.
  if (
    date.getFullYear() !== year ||
    date.getMonth() !== month! - 1 ||
    date.getDate() !== day ||
    date.getHours() !== hour ||
    date.getMinutes() !== minute
  )
    return undefined;
  return date.toISOString();
}

/** The viewer's IANA time zone (e.g. "Asia/Dhaka"), the one every test time is shown and entered in. */
export function viewerTimeZone(): string {
  return Intl.DateTimeFormat().resolvedOptions().timeZone || "UTC";
}

export function emptyTestForm(
  languages: readonly string[],
  now: Date = new Date(),
): TestFormValues {
  // A sensible start: opening at the next full hour, for a day.
  const opens = new Date(now);
  opens.setMinutes(0, 0, 0);
  opens.setHours(opens.getHours() + 1);
  const closes = new Date(opens.getTime() + 24 * 60 * 60 * 1000);
  return {
    texts: Object.fromEntries(
      languages.map((language) => [language, { title: "", description: "" }]),
    ),
    durationMinutes: "30",
    opensAt: toLocalInput(opens),
    closesAt: toLocalInput(closes),
    maxAttempts: "1",
    questionItemIds: [],
  };
}

export function testFormOf(test: Test, languages: readonly string[]): TestFormValues {
  return {
    texts: Object.fromEntries(
      languages.map((language) => {
        const text = test.translations.find((item) => item.languageCode === language);
        return [language, { title: text?.title ?? "", description: text?.description ?? "" }];
      }),
    ),
    durationMinutes: String(test.durationMinutes),
    opensAt: toLocalInput(test.opensAt),
    closesAt: toLocalInput(test.closesAt),
    maxAttempts: String(test.maxAttempts),
    questionItemIds: [...test.questions]
      .sort((a, b) => a.position - b.position)
      .map((question) => question.itemId),
  };
}

const integer = (value: string) => (/^\d{1,4}$/.test(value.trim()) ? Number(value.trim()) : NaN);

export function validateTestForm(
  values: TestFormValues,
  languages: readonly string[],
  defaultLanguage: string,
): TestFormErrors {
  const errors: TestFormErrors = {};
  for (const language of languages) {
    const entry = values.texts[language] ?? { title: "", description: "" };
    const title = normalized(entry.title);
    const description = normalized(entry.description);
    if (title.length === 0) {
      if (language === defaultLanguage)
        errors[`texts.${language}.title`] = "defaultLanguageRequired";
      else if (description.length > 0) errors[`texts.${language}.title`] = "titleRequired";
    } else if (title.length > TEST_TITLE_MAX_LENGTH)
      errors[`texts.${language}.title`] = "titleTooLong";
    if (description.length > TEST_DESCRIPTION_MAX_LENGTH)
      errors[`texts.${language}.description`] = "descriptionTooLong";
  }
  const duration = integer(values.durationMinutes);
  if (!(duration >= 1 && duration <= TEST_MAX_DURATION_MINUTES))
    errors.durationMinutes = "durationRange";
  const attempts = integer(values.maxAttempts);
  if (!(attempts >= 1 && attempts <= TEST_MAX_ATTEMPTS)) errors.maxAttempts = "attemptsRange";
  const opens = fromLocalInput(values.opensAt);
  const closes = fromLocalInput(values.closesAt);
  if (!opens) errors.opensAt = "dateRequired";
  if (!closes) errors.closesAt = "dateRequired";
  if (opens && closes && Date.parse(opens) >= Date.parse(closes)) errors.closesAt = "windowOrder";
  const ids = values.questionItemIds;
  if (ids.length === 0) errors.questions = "questionsRequired";
  else if (ids.length > TEST_MAX_QUESTIONS || new Set(ids).size !== ids.length)
    errors.questions = "questionsTooMany";
  return errors;
}

/** The API's body; call only after {@link validateTestForm} found nothing. */
export function toTestInput(values: TestFormValues, languages: readonly string[]): TestInput {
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
    durationMinutes: integer(values.durationMinutes),
    opensAt: fromLocalInput(values.opensAt)!,
    closesAt: fromLocalInput(values.closesAt)!,
    maxAttempts: integer(values.maxAttempts),
    questionItemIds: [...values.questionItemIds],
  };
}

/** Moves the question at `index` one place up (-1) or down (+1); out-of-range moves change nothing. */
export function moveQuestion(ids: readonly string[], index: number, by: -1 | 1): string[] {
  const target = index + by;
  if (index < 0 || index >= ids.length || target < 0 || target >= ids.length) return [...ids];
  const next = [...ids];
  [next[index], next[target]] = [next[target]!, next[index]!];
  return next;
}
