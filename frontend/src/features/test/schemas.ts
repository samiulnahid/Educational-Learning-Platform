import { z } from "@/lib/zod";

import { pageOf, parseOrThrow } from "@/features/academic/schemas";

/**
 * Runtime checks of the timed-test answers (L6.1; Contracts/Assessment/TestContracts.cs): a response of the wrong shape
 * becomes `client.invalid_response`, so a page shows its error state instead of a partial view. Extra fields are
 * ignored. Every instant is UTC (ISO 8601); the interface shows it in the viewer's time zone.
 *
 * L6.3: a test may hold CQ questions (typed answers per sub-question, graded by hand). Their results are released by an
 * explicit release once every answer is graded; MCQ results and CQ marks are always reported separately (never combined),
 * model answers come only after release, and marking guides never reach a Student.
 */

const anchorKind = z.enum(["Class", "Subject", "Chapter", "Topic", "Subtopic"]);
const difficulty = z.enum(["Easy", "Medium", "Hard"]);
const access = z.enum(["Preview", "Subscribed", "Locked"]);
const questionType = z.enum(["McqQuestion", "CqQuestion"]);

const testQuestionSchema = z.object({
  position: z.number().int().min(1),
  itemId: z.string().min(1),
  // The pinned version once published; the item's current published version (null when it has none).
  versionId: z.string().nullable().optional(),
  publishedVersionId: z.string().nullable().optional(),
  title: z.string().nullable().optional(),
  difficulty: difficulty.nullable().optional(),
  isReserved: z.boolean(),
  contentType: questionType.default("McqQuestion"),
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
  hasCqQuestions: z.boolean().default(false),
  // L6.3: set once the results of a test with CQs are released (explicitly, after grading).
  resultsReleasedAt: z.string().nullable().optional(),
});

const candidateSchema = z.object({
  itemId: z.string().min(1),
  versionId: z.string().min(1),
  title: z.string().nullable().optional(),
  difficulty,
  isReserved: z.boolean(),
  contentType: questionType.default("McqQuestion"),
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
      mcqQuestionCount: z.number().int().min(0).default(0),
      cqMarks: z.number().int().min(0).nullable().optional(),
      cqMaxMarks: z.number().int().min(0).nullable().optional(),
    })
    .nullable()
    .optional(),
  serverNow: z.string().min(1),
  hasCqQuestions: z.boolean().default(false),
});

/** L6.3: one sub-question of a CQ in an attempt; marks, comment and model answer only once released. */
const cqPartSchema = z.object({
  partId: z.string().min(1),
  position: z.number().int().min(1),
  maxMarks: z.number().int().min(0),
  prompt: z.string(),
  language: z.string().min(1),
  isFallback: z.boolean(),
  answer: z.string().nullable().optional(),
  marks: z.number().int().min(0).nullable().optional(),
  comment: z.string().nullable().optional(),
  modelAnswer: z.string().nullable().optional(),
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
  contentType: questionType.default("McqQuestion"),
  cqParts: z.array(cqPartSchema).nullable().optional(),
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
  hasCqQuestions: z.boolean().default(false),
  mcqQuestionCount: z.number().int().min(0).default(0),
  cqMarks: z.number().int().min(0).nullable().optional(),
  cqMaxMarks: z.number().int().min(0).nullable().optional(),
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
export type TestAttemptCqPart = z.infer<typeof cqPartSchema>;

export const parseStudentTestPage = (data: unknown) =>
  parseOrThrow(pageOf(studentTestSchema), data) as StudentTestPage;
export const parseTestAttempt = (data: unknown) => parseOrThrow(attemptSchema, data);

// ---- Grading (L6.3; Contracts/Assessment/CqGradingContracts.cs). Blind: no Student identity is ever sent. ----

const textSchema = z.object({ languageCode: z.string().min(1), text: z.string() });

const gradingSummarySchema = z.object({
  attemptId: z.string().min(1),
  status: z.enum(["InProgress", "Submitted", "Expired"]),
  finishedAt: z.string().nullable().optional(),
  isAssigned: z.boolean(),
  isAssignedToMe: z.boolean(),
  partCount: z.number().int().min(0),
  gradedCount: z.number().int().min(0),
  marks: z.number().int().min(0),
  maxMarks: z.number().int().min(0),
});

const testGradingSchema = z.object({
  testId: z.string().min(1),
  hasCqQuestions: z.boolean(),
  closesAt: z.string().min(1),
  resultsReleasedAt: z.string().nullable().optional(),
  attemptCount: z.number().int().min(0),
  ungradedPartCount: z.number().int().min(0),
  canRelease: z.boolean(),
  attempts: z.array(gradingSummarySchema),
});

const gradingPartSchema = z.object({
  partId: z.string().min(1),
  position: z.number().int().min(1),
  maxMarks: z.number().int().min(0),
  prompts: z.array(textSchema),
  modelAnswers: z.array(textSchema),
  markingGuides: z.array(textSchema),
  answer: z.string().nullable().optional(),
  marks: z.number().int().min(0).nullable().optional(),
  comment: z.string().nullable().optional(),
  gradedAt: z.string().nullable().optional(),
});

const gradingAttemptSchema = z.object({
  attemptId: z.string().min(1),
  testId: z.string().min(1),
  status: z.enum(["InProgress", "Submitted", "Expired"]),
  finishedAt: z.string().nullable().optional(),
  isAssignedToMe: z.boolean(),
  resultsReleasedAt: z.string().nullable().optional(),
  marks: z.number().int().min(0),
  maxMarks: z.number().int().min(0),
  questions: z.array(
    z.object({
      position: z.number().int().min(1),
      versionId: z.string().min(1),
      stimuli: z.array(
        z.object({ languageCode: z.string().min(1), label: z.string(), stimulus: z.string() }),
      ),
      parts: z.array(gradingPartSchema),
    }),
  ),
});

export type TestGrading = z.infer<typeof testGradingSchema>;
export type GradingAttemptSummary = z.infer<typeof gradingSummarySchema>;
export type GradingAttempt = z.infer<typeof gradingAttemptSchema>;
export type GradingPart = z.infer<typeof gradingPartSchema>;
export type GradingText = z.infer<typeof textSchema>;

export const parseTestGrading = (data: unknown) => parseOrThrow(testGradingSchema, data);
export const parseGradingAttempt = (data: unknown) => parseOrThrow(gradingAttemptSchema, data);

// ---- Forms (the API's limits: TestRules, QuizRules for the texts) ----

export const TEST_TITLE_MAX_LENGTH = 200;
export const TEST_DESCRIPTION_MAX_LENGTH = 2000;
export const TEST_MAX_QUESTIONS = 100;
export const TEST_MAX_DURATION_MINUTES = 600;
export const TEST_MAX_ATTEMPTS = 10;

/** L6.3 (CqAnswerRules): a typed CQ answer and a grader's comment, in characters after trimming. */
export const CQ_ANSWER_MAX_LENGTH = 5000;
export const CQ_COMMENT_MAX_LENGTH = 2000;
