import { z } from "@/lib/zod";

import { pageOf, parseOrThrow } from "@/features/academic/schemas";

/**
 * Runtime checks of the timed-test answers (L6.1; Contracts/Assessment/TestContracts.cs): a response of the wrong shape
 * becomes `client.invalid_response`, so a page shows its error state instead of a partial view. Extra fields are
 * ignored. Every instant is UTC (ISO 8601); the interface shows it in the viewer's time zone.
 */

const anchorKind = z.enum(["Class", "Subject", "Chapter", "Topic", "Subtopic"]);
const difficulty = z.enum(["Easy", "Medium", "Hard"]);
const access = z.enum(["Preview", "Subscribed", "Locked"]);

const testQuestionSchema = z.object({
  position: z.number().int().min(1),
  itemId: z.string().min(1),
  // The pinned version once published; the item's current published version (null when it has none).
  versionId: z.string().nullable().optional(),
  publishedVersionId: z.string().nullable().optional(),
  title: z.string().nullable().optional(),
  difficulty: difficulty.nullable().optional(),
  isReserved: z.boolean(),
});

const testSchema = z.object({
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
  durationMinutes: z.number().int().min(1),
  opensAt: z.string().min(1),
  closesAt: z.string().min(1),
  maxAttempts: z.number().int().min(1),
  questions: z.array(testQuestionSchema),
  questionCount: z.number().int().min(0),
  attemptCount: z.number().int().min(0),
  createdBy: z.string().min(1),
  createdAt: z.string(),
  publishedAt: z.string().nullable().optional(),
  publishedBy: z.string().nullable().optional(),
  version: z.string().min(1),
});

const candidateSchema = z.object({
  itemId: z.string().min(1),
  versionId: z.string().min(1),
  title: z.string().nullable().optional(),
  difficulty,
  isReserved: z.boolean(),
});

const reservationSchema = z.object({ itemId: z.string().min(1), isReserved: z.boolean() });

export type Test = z.infer<typeof testSchema>;
export type TestQuestion = z.infer<typeof testQuestionSchema>;
export type TestCandidate = z.infer<typeof candidateSchema>;
export type QuestionReservation = z.infer<typeof reservationSchema>;
export type TestPage = {
  items: Test[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};

export const parseTest = (data: unknown) => parseOrThrow(testSchema, data);
export const parseTestPage = (data: unknown) => parseOrThrow(pageOf(testSchema), data) as TestPage;
export const parseCandidates = (data: unknown) => parseOrThrow(z.array(candidateSchema), data);
export const parseReservation = (data: unknown) => parseOrThrow(reservationSchema, data);

// ---- Student ----

const studentTestSchema = z.object({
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
  durationMinutes: z.number().int().min(1),
  opensAt: z.string().min(1),
  closesAt: z.string().min(1),
  maxAttempts: z.number().int().min(1),
  attemptsUsed: z.number().int().min(0),
  state: z.enum(["Upcoming", "Open", "Closed"]),
  resultsReleased: z.boolean(),
  inProgressAttemptId: z.string().nullable().optional(),
  // Only once the results are released (the window closed).
  lastResult: z
    .object({
      attemptId: z.string().min(1),
      correctCount: z.number().int().min(0),
      questionCount: z.number().int().min(1),
      finishedAt: z.string(),
    })
    .nullable()
    .optional(),
  serverNow: z.string().min(1),
});

const attemptQuestionSchema = z.object({
  position: z.number().int().min(1),
  stem: z.string(),
  language: z.string().min(1),
  isFallback: z.boolean(),
  selectMultiple: z.boolean(),
  options: z.array(z.object({ id: z.string().min(1), text: z.string() })),
  selectedOptionIds: z.array(z.string()),
  // Filled only once the results are released (never the key before).
  isCorrect: z.boolean().nullable().optional(),
  correctOptionIds: z.array(z.string()).nullable().optional(),
  explanation: z.string().nullable().optional(),
});

const attemptSchema = z.object({
  id: z.string().min(1),
  testId: z.string().min(1),
  testTitle: z.string(),
  status: z.enum(["InProgress", "Submitted", "Expired"]),
  attemptNumber: z.number().int().min(1),
  startedAt: z.string().min(1),
  deadlineAt: z.string().min(1),
  finishedAt: z.string().nullable().optional(),
  serverNow: z.string().min(1),
  questionCount: z.number().int().min(1),
  resultsAvailableAt: z.string().min(1),
  resultsReleased: z.boolean(),
  correctCount: z.number().int().min(0).nullable().optional(),
  questions: z.array(attemptQuestionSchema),
});

export type StudentTest = z.infer<typeof studentTestSchema>;
export type StudentTestPage = {
  items: StudentTest[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};
export type TestAttempt = z.infer<typeof attemptSchema>;
export type TestAttemptQuestion = z.infer<typeof attemptQuestionSchema>;

export const parseStudentTestPage = (data: unknown) =>
  parseOrThrow(pageOf(studentTestSchema), data) as StudentTestPage;
export const parseTestAttempt = (data: unknown) => parseOrThrow(attemptSchema, data);

// ---- Forms (the API's limits: TestRules, QuizRules for the texts) ----

export const TEST_TITLE_MAX_LENGTH = 200;
export const TEST_DESCRIPTION_MAX_LENGTH = 2000;
export const TEST_MAX_QUESTIONS = 100;
export const TEST_MAX_DURATION_MINUTES = 600;
export const TEST_MAX_ATTEMPTS = 10;
