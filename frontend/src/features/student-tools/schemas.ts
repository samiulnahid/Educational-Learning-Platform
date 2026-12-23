import { z } from "@/lib/zod";

import { pageOf, parseOrThrow } from "@/features/academic/schemas";

/**
 * Runtime checks of the Student tools answers (L9a; Contracts/StudentTools/StudentToolContracts.cs): a response of the
 * wrong shape becomes `client.invalid_response`, so a view shows its error state instead of a partial one. Extra fields
 * are ignored. An Unavailable target carries no title or other fact of itself, only the Student's own bookmark or note;
 * a bookmark or note of a class no longer approved carries not even its target, class, grade or (for a note) its text
 * and version: a placeholder whose only use is to be deleted by its own id.
 */

const grade = z.number().int().min(5).max(12);

export const BOOKMARK_KINDS = ["Lesson", "Quiz", "Test"] as const;
export const TARGET_STATES = ["Available", "Locked", "Unavailable"] as const;

const bookmarkSchema = z.object({
  id: z.string().min(1),
  kind: z.enum(BOOKMARK_KINDS),
  targetId: z.string().min(1).nullable(),
  classId: z.string().min(1).nullable(),
  grade: grade.nullable(),
  state: z.enum(TARGET_STATES),
  title: z.string().nullable().optional(),
  language: z.string().nullable().optional(),
  isFallback: z.boolean().nullable().optional(),
  subjectId: z.string().nullable().optional(),
  lessonKind: z.string().nullable().optional(),
  createdAt: z.string(),
});

const bookmarkStatusSchema = z.object({
  bookmarked: z.boolean(),
  bookmarkId: z.string().nullable().optional(),
  createdAt: z.string().nullable().optional(),
});

/** One note as the lesson's own endpoints answer it (never a placeholder). */
const noteSchema = z.object({
  id: z.string().min(1),
  itemId: z.string().min(1),
  classId: z.string().min(1),
  grade,
  body: z.string(),
  version: z.number().int().min(1),
  createdAt: z.string(),
  updatedAt: z.string(),
  lessonState: z.enum(TARGET_STATES),
  lessonTitle: z.string().nullable().optional(),
  language: z.string().nullable().optional(),
  isFallback: z.boolean().nullable().optional(),
  subjectId: z.string().nullable().optional(),
});

/** A note in the list: as above, or a placeholder of a class no longer approved (no lesson, class, text or version). */
const noteListItemSchema = noteSchema.extend({
  itemId: z.string().min(1).nullable(),
  classId: z.string().min(1).nullable(),
  grade: grade.nullable(),
  body: z.string().nullable(),
  version: z.number().int().min(1).nullable(),
});

export type BookmarkKind = (typeof BOOKMARK_KINDS)[number];
export type TargetState = (typeof TARGET_STATES)[number];
export type Bookmark = z.infer<typeof bookmarkSchema>;
export type BookmarkStatus = z.infer<typeof bookmarkStatusSchema>;
export type StudentNote = z.infer<typeof noteSchema>;
export type NoteListItem = z.infer<typeof noteListItemSchema>;
type Page<T> = {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};
export type BookmarkPage = Page<Bookmark>;
export type NotePage = Page<NoteListItem>;

export const parseBookmark = (data: unknown) => parseOrThrow(bookmarkSchema, data);
export const parseBookmarkStatus = (data: unknown) => parseOrThrow(bookmarkStatusSchema, data);
export const parseBookmarkPage = (data: unknown) =>
  parseOrThrow(pageOf(bookmarkSchema), data) as BookmarkPage;
export const parseNote = (data: unknown) => parseOrThrow(noteSchema, data);
export const parseNotePage = (data: unknown) =>
  parseOrThrow(pageOf(noteListItemSchema), data) as NotePage;

/** The API's limits (StudentToolRules): checked again there, which decides. */
export const NOTE_MAX_LENGTH = 5000;
export const MAX_BOOKMARKS = 1000;
export const MAX_NOTES = 1000;

/**
 * The stored form of a note, as the API computes it: trimmed, NFC. The length is counted in UTF-16 code units, like the
 * API's `string.Length`, so the two agree on every text.
 */
export const normalizeNote = (text: string) => text.trim().normalize("NFC");

/** Whether the text is valid UTF-16: no unpaired surrogate (the API refuses one; PostgreSQL cannot store it). */
export function isWellFormed(text: string): boolean {
  for (let index = 0; index < text.length; index++) {
    const code = text.charCodeAt(index);
    if (code >= 0xd800 && code <= 0xdbff) {
      const next = text.charCodeAt(index + 1);
      if (!(next >= 0xdc00 && next <= 0xdfff)) return false;
      index++;
    } else if (code >= 0xdc00 && code <= 0xdfff) {
      return false;
    }
  }
  return true;
}

export type NoteValidationKey = "required" | "tooLong" | "invalid";

/** Mirrors SaveStudentNoteRequestValidator: 1–5,000 characters after trimming and NFC; no NUL; no lone surrogate. */
export function createNoteSchema(
  t: (key: NoteValidationKey, values?: { max: string }) => string,
  max: string,
) {
  return z.object({
    body: z.string().superRefine((value, context) => {
      if (!isWellFormed(value) || value.includes("\0")) {
        context.addIssue({ code: "custom", message: t("invalid") });
        return;
      }
      const normalized = normalizeNote(value);
      if (normalized.length === 0) context.addIssue({ code: "custom", message: t("required") });
      else if (normalized.length > NOTE_MAX_LENGTH)
        context.addIssue({ code: "custom", message: t("tooLong", { max }) });
    }),
  });
}

export type NoteForm = { body: string };
