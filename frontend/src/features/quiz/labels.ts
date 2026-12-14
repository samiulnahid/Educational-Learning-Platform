import { QUIZ_ERROR_CODES } from "@/features/quiz/api";
import { type ApiErrorMessageKey, getUserFacingMessage, isApiError } from "@/lib/api/errors";

/** The Student attempt page of a quiz attempt. */
export const attemptHref = (attemptId: string) => `/student/quiz-attempts/${attemptId}`;

const KNOWN = new Set<string>(QUIZ_ERROR_CODES);

/** `quiz.errors.<code with "_">` for the quiz error codes, otherwise the shared API message. Never server internals. */
export function quizErrorMessage(
  error: unknown,
  t: (key: string) => string,
  tApi: (key: ApiErrorMessageKey) => string,
): string {
  if (isApiError(error) && KNOWN.has(error.code)) {
    return t(`errors.${error.code.replace(/[^A-Za-z0-9]/g, "_")}`);
  }
  return getUserFacingMessage(error, tApi);
}

/** The title of a quiz in the language shown (the requested one, else the platform default, else any). */
export function quizTitle(
  translations: readonly { languageCode: string; title: string }[],
  preferred: readonly string[],
): { title: string; language: string } | undefined {
  for (const language of preferred) {
    const match = translations.find((translation) => translation.languageCode === language);
    if (match) return { title: match.title, language: match.languageCode };
  }
  const first = translations[0];
  return first ? { title: first.title, language: first.languageCode } : undefined;
}
