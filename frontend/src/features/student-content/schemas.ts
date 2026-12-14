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

const itemSchema = z.object({
  id: z.string().min(1),
  contentType: z.literal("TextNote"),
  anchorKind,
  anchorId: z.string().min(1),
  access,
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
});

export const parseMyContentPage = (data: unknown) =>
  parseOrThrow(pageOf(itemSchema), data) as Page<MyContentItem>;
export const parseMyContentItem = (data: unknown) =>
  parseOrThrow(detailSchema, data) as MyContentItemDetail;
