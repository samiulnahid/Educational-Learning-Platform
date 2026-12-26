import { expect, test } from "@playwright/test";

import {
  addBookmark,
  deleteMyNote,
  deleteMyNoteById,
  getMyNote,
  listMyBookmarks,
  listMyNotes,
  removeBookmark,
  removeBookmarkById,
  saveMyNote,
  STUDENT_TOOL_ERROR_CODES,
  STUDENT_TOOL_PATHS,
} from "@/features/student-tools/api";
import {
  bookmarkHref,
  isNoteNotFound,
  isVersionConflict,
  noteLessonHref,
  notePreview,
  pageAfterEmptyPage,
  studentToolErrorMessage,
} from "@/features/student-tools/labels";
import {
  createNoteSchema,
  isWellFormed,
  normalizeNote,
  parseBookmarkPage,
  parseNote,
  parseNotePage,
} from "@/features/student-tools/schemas";
import { listMyUpcomingTests, TEST_PATHS } from "@/features/test/api";
import type { ApiClient } from "@/lib/api/client";
import { ApiError } from "@/lib/api/errors";

import bnTools from "../../messages/bn/studentTools.json";
import enTools from "../../messages/en/studentTools.json";

/** L9a Student tools without a browser: runtime checks, request shapes, note rules (mirroring the API), links, errors. */

const bookmark = {
  id: "b1",
  kind: "Lesson",
  targetId: "i1",
  classId: "c6",
  grade: 6,
  state: "Available",
  title: "Fractions",
  language: "en",
  isFallback: false,
  subjectId: "s1",
  lessonKind: "Note",
  createdAt: "2026-12-22T10:00:00Z",
};

const page = <T>(items: T[]) => ({
  items,
  page: 1,
  pageSize: 20,
  totalCount: items.length,
  totalPages: 1,
});

test("the runtime checks accept the contract, an Unavailable target without facts, and refuse a wrong shape", () => {
  expect(parseBookmarkPage(page([bookmark])).items[0]!.title).toBe("Fractions");
  const unavailable = parseBookmarkPage(
    page([
      {
        ...bookmark,
        state: "Unavailable",
        title: null,
        language: null,
        isFallback: null,
        subjectId: null,
        lessonKind: null,
      },
    ]),
  ).items[0]!;
  expect(unavailable.title).toBeNull();
  expect(() => parseBookmarkPage(page([{ ...bookmark, kind: "Video" }]))).toThrow();
  expect(() => parseBookmarkPage(page([{ ...bookmark, state: "Hidden" }]))).toThrow();
  expect(
    parseNote({
      id: "n1",
      itemId: "i1",
      classId: "c6",
      grade: 6,
      body: "text",
      version: 2,
      createdAt: "2026-12-22T10:00:00Z",
      updatedAt: "2026-12-22T11:00:00Z",
      lessonState: "Locked",
    }).version,
  ).toBe(2);
  expect(() =>
    parseNote({
      id: "n1",
      itemId: "i1",
      classId: "c6",
      grade: 6,
      body: "x",
      version: 0,
      createdAt: "",
      updatedAt: "",
      lessonState: "Locked",
    }),
  ).toThrow();
});

test("the list requests send the filters only when set; paths encode the kind and id", async () => {
  const calls: { method: string; path: string; query?: unknown; body?: unknown }[] = [];
  const client = {
    get: async (path: string, options?: { query?: unknown }) => {
      calls.push({ method: "GET", path, query: options?.query });
      return page([]);
    },
    put: async (path: string, body?: unknown) => {
      calls.push({ method: "PUT", path, body });
      return path.includes("/notes/")
        ? {
            id: "n1",
            itemId: "i1",
            classId: "c6",
            grade: 6,
            body: "b",
            version: 1,
            createdAt: "x",
            updatedAt: "x",
            lessonState: "Available",
          }
        : bookmark;
    },
    delete: async (path: string) => {
      calls.push({ method: "DELETE", path });
      return undefined;
    },
  } as unknown as ApiClient;

  await listMyBookmarks(client, { classId: null, kind: null, page: 1 });
  await listMyBookmarks(client, { classId: "c6", kind: "Quiz", page: 2, pageSize: 5 });
  await listMyNotes(client, { classId: null, page: 1 });
  await addBookmark(client, "Test", "t/1");
  await removeBookmark(client, "Lesson", "i1");
  await removeBookmarkById(client, "b/1");
  await saveMyNote(client, "i1", { body: "b", version: null });
  await deleteMyNote(client, "i1");
  await deleteMyNoteById(client, "n/1");
  await listMyUpcomingTests(client, 1, 5);

  expect(calls).toEqual([
    { method: "GET", path: STUDENT_TOOL_PATHS.bookmarks, query: { page: 1, pageSize: 20 } },
    {
      method: "GET",
      path: STUDENT_TOOL_PATHS.bookmarks,
      query: { classId: "c6", kind: "Quiz", page: 2, pageSize: 5 },
    },
    { method: "GET", path: STUDENT_TOOL_PATHS.notes, query: { page: 1, pageSize: 20 } },
    { method: "PUT", path: "/api/v1/me/bookmarks/tests/t%2F1", body: undefined },
    { method: "DELETE", path: "/api/v1/me/bookmarks/lessons/i1" },
    { method: "DELETE", path: "/api/v1/me/bookmarks/b%2F1" },
    { method: "PUT", path: "/api/v1/me/notes/i1", body: { body: "b", version: null } },
    { method: "DELETE", path: "/api/v1/me/notes/i1" },
    { method: "DELETE", path: "/api/v1/me/notes/by-id/n%2F1" },
    { method: "GET", path: TEST_PATHS.myUpcomingTests, query: { page: 1, pageSize: 5 } },
  ]);
});

test("reading a note: the API's 204 (no body) is no note yet, null; a note is parsed; a failure is passed on", async () => {
  const answers: unknown[] = [
    undefined, // the shared client's answer to 204 No Content
    {
      id: "n1",
      itemId: "i1",
      classId: "c6",
      grade: 6,
      body: "mine",
      version: 3,
      createdAt: "x",
      updatedAt: "x",
      lessonState: "Locked",
    },
  ];
  const paths: string[] = [];
  const client = {
    get: async (path: string) => {
      paths.push(path);
      if (answers.length === 0)
        throw new ApiError({ status: 500, code: "server.error", title: "x" });
      return answers.shift();
    },
  } as unknown as ApiClient;

  expect(await getMyNote(client, "i/1")).toBeNull();
  expect((await getMyNote(client, "i1"))?.version).toBe(3);
  await expect(getMyNote(client, "i1")).rejects.toBeInstanceOf(ApiError);
  expect(paths).toEqual(["/api/v1/me/notes/i%2F1", "/api/v1/me/notes/i1", "/api/v1/me/notes/i1"]);
});

test("a stale save is told apart: changed elsewhere (409) or deleted elsewhere (404 note.not_found)", () => {
  const conflict = new ApiError({
    status: 409,
    code: "student_tools.note.version_conflict",
    title: "x",
  });
  const deleted = new ApiError({ status: 404, code: "student_tools.note.not_found", title: "x" });
  const hidden = new ApiError({ status: 404, code: "content.item.not_found", title: "x" });
  expect([isVersionConflict(conflict), isNoteNotFound(conflict)]).toEqual([true, false]);
  expect([isVersionConflict(deleted), isNoteNotFound(deleted)]).toEqual([false, true]);
  expect([isVersionConflict(hidden), isNoteNotFound(hidden)]).toEqual([false, false]);
});

test("a note is trimmed and NFC-normalized, and validated like the API (1–5,000 characters, no NUL or lone surrogate)", () => {
  expect(normalizeNote("  café  ")).toBe("café");
  expect(isWellFormed("note \u{1F4D8}")).toBe(true);
  expect(isWellFormed("bad \ud800 text")).toBe(false);
  expect(isWellFormed("\udc00 low")).toBe(false);
  expect(isWellFormed("ends high \ud83d")).toBe(false);

  const messages: string[] = [];
  const schema = createNoteSchema((key, values) => {
    messages.push(key);
    return `${key}${values?.max ?? ""}`;
  }, "5,000");
  expect(schema.safeParse({ body: "fine" }).success).toBe(true);
  expect(schema.safeParse({ body: `  ${"x".repeat(5000)}  ` }).success).toBe(true);
  expect(schema.safeParse({ body: "x".repeat(5001) }).success).toBe(false);
  expect(schema.safeParse({ body: " \n " }).success).toBe(false);
  expect(schema.safeParse({ body: "a\0b" }).success).toBe(false);
  expect(schema.safeParse({ body: `x${String.fromCharCode(0xd800)}` }).success).toBe(false);
  expect(messages).toEqual(["tooLong", "required", "invalid", "invalid"]);
});

test("a note of a class no longer approved is a list placeholder without text, lesson or class; the lesson's own endpoints never accept one", () => {
  const placeholder = {
    id: "n9",
    itemId: null,
    classId: null,
    grade: null,
    body: null,
    version: null,
    createdAt: "2026-12-22T10:00:00Z",
    updatedAt: "2026-12-22T11:00:00Z",
    lessonState: "Unavailable",
    lessonTitle: null,
    language: null,
    isFallback: null,
    subjectId: null,
  };
  const item = parseNotePage(page([placeholder])).items[0]!;
  expect([item.id, item.itemId, item.classId, item.grade, item.body, item.version]).toEqual([
    "n9",
    null,
    null,
    null,
    null,
    null,
  ]);
  expect(noteLessonHref(item)).toBeNull();
  // A single note (GET/PUT on the lesson) is always a full one, and a note without its id is refused.
  expect(() => parseNote(placeholder)).toThrow();
  expect(() => parseNotePage(page([{ ...placeholder, id: undefined }]))).toThrow();
});

test("links open the target's own page; an Unavailable target has none", () => {
  expect(bookmarkHref(bookmark as Parameters<typeof bookmarkHref>[0])).toBe("/student/content/i1");
  expect(
    bookmarkHref({ ...bookmark, kind: "Quiz", state: "Locked" } as Parameters<
      typeof bookmarkHref
    >[0]),
  ).toBe("/student/subjects/s1");
  expect(
    bookmarkHref({ ...bookmark, kind: "Test", subjectId: null } as Parameters<
      typeof bookmarkHref
    >[0]),
  ).toBe("/student/classes/c6");
  expect(
    bookmarkHref({ ...bookmark, state: "Unavailable" } as Parameters<typeof bookmarkHref>[0]),
  ).toBeNull();
  // A placeholder of a class no longer approved has no target or class at all, so no link.
  const placeholder = parseBookmarkPage(
    page([
      {
        ...bookmark,
        targetId: null,
        classId: null,
        grade: null,
        state: "Unavailable",
        title: null,
        language: null,
        isFallback: null,
        subjectId: null,
        lessonKind: null,
      },
    ]),
  ).items[0]!;
  expect([placeholder.targetId, placeholder.classId, placeholder.grade]).toEqual([
    null,
    null,
    null,
  ]);
  expect(bookmarkHref(placeholder)).toBeNull();
  expect(noteLessonHref({ itemId: "i1", lessonState: "Locked" })).toBe("/student/content/i1");
  expect(noteLessonHref({ itemId: "i1", lessonState: "Unavailable" })).toBeNull();
  expect(noteLessonHref({ itemId: null, lessonState: "Unavailable" })).toBeNull();
});

test("a note preview is its first line, shortened by characters (never splitting a Bangla or emoji character)", () => {
  expect(notePreview("first\nsecond")).toBe("first");
  expect(notePreview("অধ্যায়".repeat(3), 4)).toBe(
    `${Array.from("অধ্যায়অধ্যায়অধ্যায়").slice(0, 4).join("")}…`,
  );
  expect(notePreview("\u{1F4D8}\u{1F4D8}", 1)).toBe("\u{1F4D8}…");
});

test("an empty later page steps back to the last page with rows, or page 1; a page with rows or page 1 stays", () => {
  const list = (page: number, totalPages: number, rows: number) => ({
    page,
    totalPages,
    items: Array.from({ length: rows }, (_, index) => index),
  });
  // The only row of page 2 deleted: 20 rows left, one page.
  expect(pageAfterEmptyPage(2, list(2, 1, 0))).toBe(1);
  // Page 4 emptied while 45 rows are left (three pages): the last of them.
  expect(pageAfterEmptyPage(4, list(4, 3, 0))).toBe(3);
  // Nothing left at all (the others deleted in another window): page 1, which shows the empty state.
  expect(pageAfterEmptyPage(3, list(3, 0, 0))).toBe(1);
  // Never forward or in place, even if the totals disagree with the empty page: stepping back always ends.
  expect(pageAfterEmptyPage(3, list(3, 5, 0))).toBe(2);
  // A page that still has rows, page 1 (its own empty state), no data yet, or the previous page's data while the
  // new page loads: nothing to do.
  expect(pageAfterEmptyPage(2, list(2, 2, 3))).toBeNull();
  expect(pageAfterEmptyPage(1, list(1, 0, 0))).toBeNull();
  expect(pageAfterEmptyPage(2, undefined)).toBeNull();
  expect(pageAfterEmptyPage(3, list(2, 2, 0))).toBeNull();
});

test("every tool error code has its own text in both languages; others use the shared messages", () => {
  for (const code of STUDENT_TOOL_ERROR_CODES) {
    const key = code.replace(/[^A-Za-z0-9]/g, "_") as keyof typeof enTools.errors;
    expect(enTools.errors[key], code).toBeTruthy();
    expect(bnTools.errors[key], code).toBeTruthy();
    const message = studentToolErrorMessage(
      new ApiError({ status: 409, code, title: "x" }),
      (k) =>
        k.startsWith("errors.") ? enTools.errors[k.slice(7) as keyof typeof enTools.errors] : k,
      () => "shared",
    );
    expect(message).toBe(enTools.errors[key]);
  }
  expect(
    studentToolErrorMessage(
      new ApiError({ status: 500, code: "server.error", title: "x" }),
      (k) => k,
      () => "shared",
    ),
  ).toBe("shared");
});

test("the Bangla catalog uses Western digits for its fixed numbers", () => {
  expect(JSON.stringify(bnTools)).not.toMatch(/[০-৯]/);
  expect(bnTools.errors.student_tools_bookmark_limit_reached).toContain("1,000");
});
