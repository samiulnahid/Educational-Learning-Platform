import { z } from "@/lib/zod";

import { pageOf, parseOrThrow } from "@/features/academic/schemas";
import type { Page } from "@/features/academic/api";
import type { MyContentItem, MyContentItemDetail } from "@/features/student-content/api";

/**
 * Runtime checks of the Student content answers (C.2), mirroring Contracts/Content/StudentContentContracts.cs: a
 * response of the wrong shape becomes `client.invalid_response`, so a page shows its error state instead of a
 * partial view. Extra fields are ignored. A list entry never carries text: titles only.
 */

const anchorKind = z.enum(["Class", "Subject", "Chapter", "Topic", "Subtopic"]);
const access = z.enum(["Preview", "Subscribed", "Locked"]);
// L2.1: the kind of a lesson.
const kind = z.enum([
  "Note",
  "Overview",
  "LearningObjectives",
  "Explanation",
  "Definition",
  "Formula",
  "FormulaSheet",
  "Example",
  "Application",
  "CommonMistakes",
  "StepByStep",
]);

/** L2.1: a file of the published version, sent only to a Student whose subscription opens the lesson. */
const fileSchema = z.object({
  id: z.string().min(1),
  type: z.enum(["Pdf", "Png", "Jpeg", "Webp"]),
  fileName: z.string().min(1),
  sizeBytes: z.number().int().min(1),
});

const itemSchema = z.object({
  id: z.string().min(1),
  contentType: z.literal("TextNote"),
  anchorKind,
  anchorId: z.string().min(1),
  access,
  kind,
  text: z.object({
    title: z.string().min(1),
    language: z.string().min(1),
    isFallback: z.boolean(),
  }),
});

const detailSchema = z.object({
  id: z.string().min(1),
  contentType: z.literal("TextNote"),
  anchorKind,
  anchorId: z.string().min(1),
  classId: z.string().min(1),
  access,
  title: z.string().min(1),
  body: z.string(),
  language: z.string().min(1),
  isFallback: z.boolean(),
  publishedAt: z.string().nullable().optional(),
  kind,
  files: z.array(fileSchema),
});

export const parseMyContentPage = (data: unknown) =>
  parseOrThrow(pageOf(itemSchema), data) as Page<MyContentItem>;
export const parseMyContentItem = (data: unknown) =>
  parseOrThrow(detailSchema, data) as MyContentItemDetail;
