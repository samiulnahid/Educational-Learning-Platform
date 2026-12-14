import type { AnchorKind, QuestionDifficulty } from "@/features/content/api";
import {
  parseAttempt,
  parseQuiz,
  parseQuizPage,
  parseStudentQuizPage,
  type Quiz,
  type QuizAttempt,
  type QuizPage,
  type StudentQuizPage,
} from "@/features/quiz/schemas";
import type { ApiClient } from "@/lib/api/client";
import type { paths } from "@/lib/api/schema";

/**
 * Practice quizzes (L5; docs/api/README.md). Admin: `quiz.manage` configures, publishes, unpublishes and archives;
 * `content.preview` sets the free-preview designation; reads need either. Student: the published quizzes of a visible
 * anchor of an approved class, attempts with a server-side random selection, and grading on submission — the key and
 * the explanations come only with a submitted attempt. The API decides every request; this code displays its answers.
 */

export const QUIZ_PATHS = {
  quizzes: "/api/v1/quizzes",
  quiz: "/api/v1/quizzes/{quizId}",
  preview: "/api/v1/quizzes/{quizId}/preview",
  myQuizzes: "/api/v1/me/quizzes",
  startAttempt: "/api/v1/me/quizzes/{quizId}/attempts",
  attempt: "/api/v1/me/quiz-attempts/{attemptId}",
  submit: "/api/v1/me/quiz-attempts/{attemptId}/submit",
} as const satisfies Record<string, keyof paths>;

export const QUIZ_PAGE_SIZE = 20;

/** The quiz error codes the interface explains itself (`quiz.errors.<code with "_">`). */
export const QUIZ_ERROR_CODES = [
  "assessment.quiz.not_found",
  "assessment.quiz.not_editable",
  "assessment.quiz.invalid_transition",
  "assessment.quiz.version_conflict",
  "assessment.quiz.not_enough_questions",
  "assessment.quiz.title_required_language",
  "assessment.quiz.archived",
  "assessment.quiz.preview_not_published",
  "assessment.quiz.author_only",
  "assessment.quiz.self_publish_forbidden",
  "assessment.attempt.not_found",
  "assessment.attempt.already_submitted",
  "assessment.attempt.invalid_answer",
  "assessment.attempt.questions_changed",
  "content.subscription_required",
  "content.anchor.not_found",
  "content.anchor.not_published",
] as const;

export type QuizAction = "publish" | "unpublish" | "archive";
export type QuizTextInput = { languageCode: string; title: string; description: string | null };
export type QuizRuleInput = { difficulty: QuestionDifficulty | null; questionCount: number };

const enc = encodeURIComponent;
const quizPath = (id: string) => QUIZ_PATHS.quiz.replace("{quizId}", enc(id));
type Signal = { signal?: AbortSignal };

const body = (translations: readonly QuizTextInput[], rules: readonly QuizRuleInput[]) => ({
  translations: translations.map(({ languageCode, title, description }) => ({
    languageCode,
    title,
    description,
  })),
  rules: rules.map(({ difficulty, questionCount }) => ({ difficulty, questionCount })),
});

export async function listQuizzes(
  client: Pick<ApiClient, "get">,
  anchorKind: AnchorKind,
  anchorId: string,
  page: number,
  options?: Signal,
): Promise<QuizPage> {
  return parseQuizPage(
    await client.get<unknown>(QUIZ_PATHS.quizzes, {
      query: { anchorKind, anchorId, page, pageSize: QUIZ_PAGE_SIZE },
      ...options,
    }),
  );
}

export async function createQuiz(
  client: Pick<ApiClient, "post">,
  input: {
    anchorKind: AnchorKind;
    anchorId: string;
    translations: QuizTextInput[];
    rules: QuizRuleInput[];
  },
): Promise<Quiz> {
  return parseQuiz(
    await client.post<unknown>(QUIZ_PATHS.quizzes, {
      anchorKind: input.anchorKind,
      anchorId: input.anchorId,
      ...body(input.translations, input.rules),
    }),
  );
}

export async function updateQuiz(
  client: Pick<ApiClient, "put">,
  id: string,
  input: { version: string; translations: QuizTextInput[]; rules: QuizRuleInput[] },
): Promise<Quiz> {
  return parseQuiz(
    await client.put<unknown>(quizPath(id), {
      version: input.version,
      ...body(input.translations, input.rules),
    }),
  );
}

export async function runQuizAction(
  client: Pick<ApiClient, "post">,
  id: string,
  action: QuizAction,
  version: string,
): Promise<Quiz> {
  return parseQuiz(await client.post<unknown>(`${quizPath(id)}/${action}`, { version }));
}

export async function setQuizPreview(
  client: Pick<ApiClient, "put">,
  id: string,
  input: { preview: boolean; version: string },
): Promise<Quiz> {
  return parseQuiz(
    await client.put<unknown>(QUIZ_PATHS.preview.replace("{quizId}", enc(id)), {
      preview: input.preview,
      version: input.version,
    }),
  );
}

// ---- Student ----

export async function listMyQuizzes(
  client: Pick<ApiClient, "get">,
  anchorKind: AnchorKind,
  anchorId: string,
  page: number,
  options?: Signal,
): Promise<StudentQuizPage> {
  return parseStudentQuizPage(
    await client.get<unknown>(QUIZ_PATHS.myQuizzes, {
      query: { anchorKind, anchorId, page, pageSize: QUIZ_PAGE_SIZE },
      ...options,
    }),
  );
}

/** Starts an attempt, or answers the Student's attempt in progress (one per quiz). */
export async function startAttempt(
  client: Pick<ApiClient, "post">,
  quizId: string,
): Promise<QuizAttempt> {
  return parseAttempt(
    await client.post<unknown>(QUIZ_PATHS.startAttempt.replace("{quizId}", enc(quizId))),
  );
}

export async function getAttempt(
  client: Pick<ApiClient, "get">,
  id: string,
  options?: Signal,
): Promise<QuizAttempt> {
  return parseAttempt(
    await client.get<unknown>(QUIZ_PATHS.attempt.replace("{attemptId}", enc(id)), options),
  );
}

/** Submits every answer at once (unanswered questions with no options); the attempt is graded and final. */
export async function submitAttempt(
  client: Pick<ApiClient, "post">,
  id: string,
  answers: readonly { position: number; optionIds: readonly string[] }[],
): Promise<QuizAttempt> {
  return parseAttempt(
    await client.post<unknown>(QUIZ_PATHS.submit.replace("{attemptId}", enc(id)), {
      answers: answers.map(({ position, optionIds }) => ({ position, optionIds: [...optionIds] })),
    }),
  );
}
