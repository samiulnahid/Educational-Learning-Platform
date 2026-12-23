import {
  type Bookmark,
  type BookmarkKind,
  type BookmarkPage,
  type BookmarkStatus,
  type NotePage,
  parseBookmark,
  parseBookmarkPage,
  parseBookmarkStatus,
  parseNote,
  parseNotePage,
  type StudentNote,
} from "@/features/student-tools/schemas";
import type { ApiClient } from "@/lib/api/client";
import type { paths } from "@/lib/api/schema";

/**
 * Student tools (L9a; docs/api/README.md): the signed-in Student's own bookmarks of lessons, practice quizzes and tests,
 * and plain-text notes on lessons, in the classes the API currently approves. The API decides everything: who may call
 * (Student role only), which targets may be bookmarked or noted (visible in an approved class now; a Locked one too),
 * each target's state now, the limits and the note versions. A bookmark or note never grants access: opening its target
 * keeps every access check. Never cached by the browser (`no-store`).
 */

export const STUDENT_TOOL_PATHS = {
  bookmarks: "/api/v1/me/bookmarks",
  bookmark: "/api/v1/me/bookmarks/{kind}/{targetId}",
  bookmarkById: "/api/v1/me/bookmarks/{bookmarkId}",
  notes: "/api/v1/me/notes",
  note: "/api/v1/me/notes/{itemId}",
  noteById: "/api/v1/me/notes/by-id/{noteId}",
} as const satisfies Record<string, keyof paths>;

export const BOOKMARK_PAGE_SIZE = 20;
export const NOTE_PAGE_SIZE = 20;
/** The dashboard's recent bookmarks and notes. */
export const RECENT_SIZE = 5;

/** The error codes the tool views explain themselves (`studentTools.errors.<code with "_">`). */
export const STUDENT_TOOL_ERROR_CODES = [
  "student_tools.bookmark.limit_reached",
  "student_tools.note.not_found",
  "student_tools.note.version_conflict",
  "student_tools.note.limit_reached",
  "content.item.not_found",
  "assessment.quiz.not_found",
  "assessment.test.not_found",
] as const;

/** The path segment of each kind. */
export const KIND_SEGMENT: Record<BookmarkKind, "lessons" | "quizzes" | "tests"> = {
  Lesson: "lessons",
  Quiz: "quizzes",
  Test: "tests",
};

type Signal = { signal?: AbortSignal };

const enc = encodeURIComponent;
const bookmarkPath = (kind: BookmarkKind, targetId: string) =>
  STUDENT_TOOL_PATHS.bookmark
    .replace("{kind}", KIND_SEGMENT[kind])
    .replace("{targetId}", enc(targetId));
const notePath = (itemId: string) => STUDENT_TOOL_PATHS.note.replace("{itemId}", enc(itemId));

export type BookmarkFilter = {
  classId: string | null;
  kind: BookmarkKind | null;
  page: number;
  pageSize?: number;
};
export type NoteFilter = { classId: string | null; page: number; pageSize?: number };

export async function listMyBookmarks(
  client: Pick<ApiClient, "get">,
  filter: BookmarkFilter,
  options?: Signal,
): Promise<BookmarkPage> {
  return parseBookmarkPage(
    await client.get<unknown>(STUDENT_TOOL_PATHS.bookmarks, {
      query: {
        ...(filter.classId ? { classId: filter.classId } : {}),
        ...(filter.kind ? { kind: filter.kind } : {}),
        page: filter.page,
        pageSize: filter.pageSize ?? BOOKMARK_PAGE_SIZE,
      },
      ...options,
    }),
  );
}

export async function getBookmarkStatus(
  client: Pick<ApiClient, "get">,
  kind: BookmarkKind,
  targetId: string,
  options?: Signal,
): Promise<BookmarkStatus> {
  return parseBookmarkStatus(await client.get<unknown>(bookmarkPath(kind, targetId), options));
}

/** Adds the bookmark, or answers the existing one (idempotent). */
export async function addBookmark(
  client: Pick<ApiClient, "put">,
  kind: BookmarkKind,
  targetId: string,
): Promise<Bookmark> {
  return parseBookmark(await client.put<unknown>(bookmarkPath(kind, targetId)));
}

/** Removes the bookmark; nothing left to remove is success too. */
export async function removeBookmark(
  client: Pick<ApiClient, "delete">,
  kind: BookmarkKind,
  targetId: string,
): Promise<void> {
  await client.delete<unknown>(bookmarkPath(kind, targetId));
}

/**
 * Removes one of the Student's own bookmarks by its id, whatever its target's state or class (the only way to clear a
 * placeholder of a class no longer approved). The API answers 204 in every case and never opens the target.
 */
export async function removeBookmarkById(
  client: Pick<ApiClient, "delete">,
  bookmarkId: string,
): Promise<void> {
  await client.delete<unknown>(
    STUDENT_TOOL_PATHS.bookmarkById.replace("{bookmarkId}", enc(bookmarkId)),
  );
}

export async function listMyNotes(
  client: Pick<ApiClient, "get">,
  filter: NoteFilter,
  options?: Signal,
): Promise<NotePage> {
  return parseNotePage(
    await client.get<unknown>(STUDENT_TOOL_PATHS.notes, {
      query: {
        ...(filter.classId ? { classId: filter.classId } : {}),
        page: filter.page,
        pageSize: filter.pageSize ?? NOTE_PAGE_SIZE,
      },
      ...options,
    }),
  );
}

export async function getMyNote(
  client: Pick<ApiClient, "get">,
  itemId: string,
  options?: Signal,
): Promise<StudentNote | null> {
  const body = await client.get<unknown>(notePath(itemId), options);
  return body === undefined ? null : parseNote(body);
}

/** Creates the note (`version` null) or replaces its text (the version last read; a stale one is a conflict). */
export async function saveMyNote(
  client: Pick<ApiClient, "put">,
  itemId: string,
  input: { body: string; version: number | null },
): Promise<StudentNote> {
  return parseNote(await client.put<unknown>(notePath(itemId), input));
}

export async function deleteMyNote(
  client: Pick<ApiClient, "delete">,
  itemId: string,
): Promise<void> {
  await client.delete<unknown>(notePath(itemId));
}

/**
 * Deletes one of the Student's own notes by its id, for good, whatever its lesson or class (a placeholder of a class no
 * longer approved included). The API answers `204` whether or not there was such a note of theirs.
 */
export async function deleteMyNoteById(
  client: Pick<ApiClient, "delete">,
  noteId: string,
): Promise<void> {
  await client.delete<unknown>(STUDENT_TOOL_PATHS.noteById.replace("{noteId}", enc(noteId)));
}
