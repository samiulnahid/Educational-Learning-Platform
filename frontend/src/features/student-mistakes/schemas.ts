import { z } from "@/lib/zod";

import { pageOf, parseOrThrow } from "@/features/academic/schemas";
import { attemptQuestionSchema } from "@/features/quiz/schemas";

/**
 * Runtime checks of the mistake and revision answers (L8a; Contracts/Assessment/StudentMistakeContracts.cs): a response
 * of the wrong shape becomes `client.invalid_response`, so a view shows its error state instead of a partial one. Extra
 * fields are ignored. The mistake log never carries options, the key or explanations; a revision attempt carries them
 * only once it is submitted (the same question shape as a practice quiz attempt).
 */

const count = z.number().int().min(0);
const grade = z.number().int().min(5).max(12);

const classSummarySchema = z.object({
  classId: z.string().min(1),
  grade,
  open: count,
  resolved: count,
  revisable: count,
  inProgressRevisionAttemptId: z.string().min(1).nullable().optional(),
});

const summarySchema = z.object({ classes: z.array(classSummarySchema) });

export const REVISION_STATES = ["Available", "Locked", "Updated", "Unavailable"] as const;

const mistakeSchema = z.object({
  versionId: z.string().min(1),
  itemId: z.string().min(1),
  classId: z.string().min(1),
  status: z.enum(["Open", "Resolved"]),
  wrongCount: z.number().int().min(1),
  firstWrongAt: z.string(),
  lastWrongAt: z.string(),
  resolvedAt: z.string().nullable().optional(),
  stem: z.string(),
  language: z.string().min(1),
  isFallback: z.boolean(),
  revision: z.enum(REVISION_STATES).nullable().optional(),
  lastWrongKind: z.enum(["Quiz", "Test", "Revision"]),
  lastWrongAttemptId: z.string().min(1),
});

const revisionAttemptSchema = z.object({
  id: z.string().min(1),
  classId: z.string().min(1),
  grade,
  status: z.enum(["InProgress", "Submitted"]),
  startedAt: z.string(),
  submittedAt: z.string().nullable().optional(),
  questionCount: z.number().int().min(1),
  correctCount: count.nullable().optional(),
  questions: z.array(attemptQuestionSchema),
});

export type ClassMistakeSummary = z.infer<typeof classSummarySchema>;
export type MistakeSummary = z.infer<typeof summarySchema>;
export type Mistake = z.infer<typeof mistakeSchema>;
export type RevisionState = (typeof REVISION_STATES)[number];
export type RevisionAttempt = z.infer<typeof revisionAttemptSchema>;
export type MistakePage = {
  items: Mistake[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};

export const parseMistakeSummary = (data: unknown) => parseOrThrow(summarySchema, data);
export const parseMistakePage = (data: unknown) =>
  parseOrThrow(pageOf(mistakeSchema), data) as MistakePage;
export const parseRevisionAttempt = (data: unknown) => parseOrThrow(revisionAttemptSchema, data);

/** The API's limit of questions in one revision (RevisionRules.MaxQuestions). */
export const REVISION_MAX_QUESTIONS = 50;
export const REVISION_DEFAULT_QUESTIONS = 10;
