import { z } from "@/lib/zod";

import { pageOf, parseOrThrow } from "@/features/academic/schemas";

/**
 * Runtime checks of the progress answers (L7a; Contracts/Assessment/StudentProgressContracts.cs): a response of the
 * wrong shape becomes `client.invalid_response`, so a view shows its error state instead of a partial one. Extra fields
 * are ignored. Every amount is a raw count; MCQ counts and CQ marks are separate fields and never added together.
 */

const count = z.number().int().min(0);

const practiceSchema = z.object({
  available: count,
  attempted: count,
  correctCount: count,
  questionCount: count,
});

const testsSchema = z.object({
  available: count,
  attempted: count,
  awaitingResults: count,
  mcqCorrectCount: count,
  mcqQuestionCount: count,
  cqMarks: count,
  cqMaxMarks: count,
});

const totalsSchema = z.object({ practice: practiceSchema, tests: testsSchema });

const textSchema = z.object({
  name: z.string().min(1),
  description: z.string().nullable().optional(),
  language: z.string().min(1),
  isFallback: z.boolean(),
});

const grade = z.number().int().min(5).max(12);

const summarySchema = z.object({
  classes: z.array(z.object({ classId: z.string().min(1), grade, totals: totalsSchema })),
});

const topicSchema = z.object({ id: z.string().min(1), text: textSchema, totals: totalsSchema });
const chapterSchema = topicSchema.extend({ topics: z.array(topicSchema) });
const subjectSchema = topicSchema.extend({ chapters: z.array(chapterSchema) });

const classProgressSchema = z.object({
  classId: z.string().min(1),
  grade,
  totals: totalsSchema,
  subjects: z.array(subjectSchema),
});

const nullableCount = count.nullable().optional();

const attemptSchema = z.object({
  kind: z.enum(["Quiz", "Test"]),
  attemptId: z.string().min(1),
  activityId: z.string().min(1),
  classId: z.string().min(1),
  title: z.string().min(1),
  language: z.string().min(1),
  isFallback: z.boolean(),
  status: z.enum(["InProgress", "Submitted", "Expired"]),
  attemptNumber: z.number().int().min(1).nullable().optional(),
  questionCount: count,
  startedAt: z.string(),
  finishedAt: z.string().nullable().optional(),
  resultsAvailable: z.boolean(),
  correctCount: nullableCount,
  mcqQuestionCount: nullableCount,
  cqMarks: nullableCount,
  cqMaxMarks: nullableCount,
});

export type ProgressTotals = z.infer<typeof totalsSchema>;
export type PracticeProgress = z.infer<typeof practiceSchema>;
export type TestProgress = z.infer<typeof testsSchema>;
export type ProgressSummary = z.infer<typeof summarySchema>;
export type ClassProgress = z.infer<typeof classProgressSchema>;
export type SubjectProgress = z.infer<typeof subjectSchema>;
export type ChapterProgress = z.infer<typeof chapterSchema>;
export type TopicProgress = z.infer<typeof topicSchema>;
export type AttemptHistoryItem = z.infer<typeof attemptSchema>;
export type AttemptHistoryPage = {
  items: AttemptHistoryItem[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};

export const parseProgressSummary = (data: unknown) => parseOrThrow(summarySchema, data);
export const parseClassProgress = (data: unknown) => parseOrThrow(classProgressSchema, data);
export const parseAttemptHistory = (data: unknown) =>
  parseOrThrow(pageOf(attemptSchema), data) as AttemptHistoryPage;
