import { STUDENT_TOOL_ERROR_CODES } from "@/features/student-tools/api";
import type { Bookmark, NoteListItem } from "@/features/student-tools/schemas";
import { myClassHref, mySubjectHref } from "@/features/student-academic/labels";
import { myContentItemHref } from "@/features/student-content/labels";
import { type ApiErrorMessageKey, getUserFacingMessage, isApiError } from "@/lib/api/errors";

/** Display helpers of the Student tools (L9a). The API decides every state; these only pick texts and links. */

export const myBookmarksHref = "/student/bookmarks";
export const myNotesHref = "/student/notes";

/**
 * Where a bookmark opens: a lesson's own page; a quiz or test on its subject's page (which lists those of the subject
 * and, inside each chapter, of its chapters, topics and subtopics; there is no chapter or topic page), or its class's
 * page when it sits on the class itself. An Unavailable target has no link (the API shows nothing of it), nor has a
 * placeholder of a class no longer approved (no target or class at all). The page opened keeps every access check of
 * its own: a bookmark grants nothing.
 */
export function bookmarkHref(
  bookmark: Pick<Bookmark, "kind" | "targetId" | "classId" | "state" | "subjectId">,
) {
  if (bookmark.state === "Unavailable" || !bookmark.targetId || !bookmark.classId) return null;
  if (bookmark.kind === "Lesson") return myContentItemHref(bookmark.targetId);
  return bookmark.subjectId ? mySubjectHref(bookmark.subjectId) : myClassHref(bookmark.classId);
}

/** A note's lesson page, unless the lesson is Unavailable now (or the note is a placeholder without its lesson). */
export const noteLessonHref = (note: Pick<NoteListItem, "itemId" | "lessonState">) =>
  note.lessonState === "Unavailable" || !note.itemId ? null : myContentItemHref(note.itemId);

/** The first line of a note, shortened for a list (the full text is on the lesson page). */
export function notePreview(body: string, max = 160): string {
  const firstLine = body.split(/\r?\n/, 1)[0] ?? "";
  const chars = Array.from(firstLine);
  return chars.length > max ? `${chars.slice(0, max).join("")}…` : firstLine;
}

const KNOWN = new Set<string>(STUDENT_TOOL_ERROR_CODES);

/** `studentTools.errors.<code with "_">` for the tool error codes, otherwise the shared API message. */
export function studentToolErrorMessage(
  error: unknown,
  t: (key: string) => string,
  tApi: (key: ApiErrorMessageKey) => string,
): string {
  if (isApiError(error) && KNOWN.has(error.code)) {
    return t(`errors.${error.code.replace(/[^A-Za-z0-9]/g, "_")}`);
  }
  return getUserFacingMessage(error, tApi);
}

export const isVersionConflict = (error: unknown) =>
  isApiError(error) && error.code === "student_tools.note.version_conflict";

/** The note was deleted meanwhile (in another window): its text can be kept as a new note. */
export const isNoteNotFound = (error: unknown) =>
  isApiError(error) && error.code === "student_tools.note.not_found";
