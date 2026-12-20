import { z } from "@/lib/zod";

import { pageOf, parseOrThrow } from "@/features/academic/schemas";

/**
 * Runtime checks of the quiz answers (L5; Contracts/Assessment/QuizContracts.cs): a response of the wrong shape becomes
 * `client.invalid_response`, so a page shows its error state instead of a partial view. Extra fields are ignored.
 */

const anchorKind = z.enum(["Class", "Subject", "Chapter", "Topic", "Subtopic"]);
const difficulty = z.enum(["Easy", "Medium", "Hard"]);
const access = z.enum(["Preview", "Subscribed", "Locked"]);

const quizSchema = z.object({
  id: z.string().min(1),
  classId: z.string().min(1),
  anchorKind,
  anchorId: z.string().min(1),
  status: z.enum(["Draft", "Published", "Archived"]),
  isPreview: z.boolean(),
  translations: z.array(
    z.object({
      languageCode: z.string().min(1),
      title: z.string(),
      description: z.string().nullable().optional(),
    }),
  ),
  rules: z.array(
    z.object({
      position: z.number().int().min(1),
      difficulty: difficulty.nullable().optional(),
      questionCount: z.number().int().min(1),
      available: z.number().int().min(0),
    }),
  ),
  questionCount: z.number().int().min(0),
  createdBy: z.string().min(1),
  createdAt: z.string(),
  publishedAt: z.string().nullable().optional(),
  publishedBy: z.string().nullable().optional(),
  version: z.string().min(1),
});

export type Quiz = z.infer<typeof quizSchema>;
export type QuizPage = {
  items: Quiz[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};

export const parseQuiz = (data: unknown) => parseOrThrow(quizSchema, data);
export const parseQuizPage = (data: unknown) => parseOrThrow(pageOf(quizSchema), data) as QuizPage;

// ---- Student ----

const studentQuizSchema = z.object({
  id: z.string().min(1),
  anchorKind,
  anchorId: z.string().min(1),
  classId: z.string().min(1),
  access,
  title: z.string().min(1),
  description: z.string().nullable().optional(),
  language: z.string().min(1),
  isFallback: z.boolean(),
  questionCount: z.number().int().min(1),
  inProgressAttemptId: z.string().nullable().optional(),
  lastResult: z
    .object({
      attemptId: z.string().min(1),
      correctCount: z.number().int().min(0),
      questionCount: z.number().int().min(1),
      submittedAt: z.string(),
    })
    .nullable()
    .optional(),
});

export const attemptQuestionSchema = z.object({
  position: z.number().int().min(1),
  stem: z.string(),
  language: z.string().min(1),
  isFallback: z.boolean(),
  selectMultiple: z.boolean(),
  options: z.array(z.object({ id: z.string().min(1), text: z.string() })),
  // Filled only once the attempt is submitted (never the key before).
  selectedOptionIds: z.array(z.string()).nullable().optional(),
  isCorrect: z.boolean().nullable().optional(),
  correctOptionIds: z.array(z.string()).nullable().optional(),
  explanation: z.string().nullable().optional(),
});

const attemptSchema = z.object({
  id: z.string().min(1),
  quizId: z.string().min(1),
  quizTitle: z.string(),
  status: z.enum(["InProgress", "Submitted"]),
  startedAt: z.string(),
  submittedAt: z.string().nullable().optional(),
  questionCount: z.number().int().min(1),
  correctCount: z.number().int().min(0).nullable().optional(),
  questions: z.array(attemptQuestionSchema),
});

export type StudentQuiz = z.infer<typeof studentQuizSchema>;
export type StudentQuizPage = {
  items: StudentQuiz[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};
export type QuizAttempt = z.infer<typeof attemptSchema>;
export type QuizAttemptQuestion = z.infer<typeof attemptQuestionSchema>;

export const parseStudentQuizPage = (data: unknown) =>
  parseOrThrow(pageOf(studentQuizSchema), data) as StudentQuizPage;
export const parseAttempt = (data: unknown) => parseOrThrow(attemptSchema, data);

// ---- Forms (the API's limits: QuizRules) ----

export const QUIZ_TITLE_MAX_LENGTH = 200;
export const QUIZ_DESCRIPTION_MAX_LENGTH = 2000;
export const QUIZ_MAX_RULES = 10;
export const QUIZ_MAX_QUESTIONS_PER_RULE = 50;
export const QUIZ_MAX_QUESTIONS = 100;
