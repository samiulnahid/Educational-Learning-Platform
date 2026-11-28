import { z } from "@/lib/zod";

import { pageOf, parseOrThrow } from "@/features/academic/schemas";
import type {
  MyChapter,
  MyClass,
  MySubject,
  MySubjectDetail,
  MyTopic,
  Page,
} from "@/features/student-academic/api";

/**
 * Runtime checks of the Student browsing answers (C.1c), mirroring the C.1a contracts: a response of
 * the wrong shape becomes `client.invalid_response`, so a page shows its error state instead of a
 * partial view. Extra fields are ignored.
 */

const textSchema = z.object({
  name: z.string().min(1),
  description: z.string().nullable().optional(),
  language: z.string().min(1),
  isFallback: z.boolean(),
});

const classSchema = z.object({ id: z.string().min(1), grade: z.number().int().min(5).max(12) });

const subjectSchema = z.object({
  id: z.string().min(1),
  classId: z.string().min(1),
  text: textSchema,
  groups: z.array(z.string()),
});

const subjectDetailSchema = subjectSchema.extend({ classGrade: z.number().int().min(5).max(12) });

const nodeSchema = z.object({ id: z.string().min(1), text: textSchema });

const topicSchema = nodeSchema.extend({ subtopics: z.array(nodeSchema) });

export const parseMyClassPage = (data: unknown) =>
  parseOrThrow(pageOf(classSchema), data) as Page<MyClass>;
export const parseMySubjectPage = (data: unknown) =>
  parseOrThrow(pageOf(subjectSchema), data) as Page<MySubject>;
export const parseMySubjectDetail = (data: unknown) =>
  parseOrThrow(subjectDetailSchema, data) as MySubjectDetail;
export const parseMyChapterPage = (data: unknown) =>
  parseOrThrow(pageOf(nodeSchema), data) as Page<MyChapter>;
export const parseMyTopicPage = (data: unknown) =>
  parseOrThrow(pageOf(topicSchema), data) as Page<MyTopic>;
