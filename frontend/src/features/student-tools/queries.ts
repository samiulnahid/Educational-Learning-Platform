"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  addBookmark,
  type BookmarkFilter,
  deleteMyNote,
  deleteMyNoteById,
  getBookmarkStatus,
  getMyNote,
  listMyBookmarks,
  listMyNotes,
  type NoteFilter,
  removeBookmark,
  removeBookmarkById,
  saveMyNote,
} from "@/features/student-tools/api";
import type { BookmarkKind, StudentNote } from "@/features/student-tools/schemas";
import { apiClient } from "@/lib/api/client";

/**
 * Student tools data in the browser (L9a). Sign-in and sign-out clear the whole query cache. Every view is reloaded when
 * it is opened again (`staleTime: 0`): a target just withdrawn, a class just revoked or a note just changed in another
 * window is never shown from a stale copy. Adding or removing a bookmark and saving or deleting a note reload the lists.
 */
export const studentToolKeys = {
  all: ["student-tools"] as const,
  bookmarks: () => ["student-tools", "bookmarks"] as const,
  bookmarkList: (filter: BookmarkFilter) =>
    [
      "student-tools",
      "bookmarks",
      "list",
      filter.classId ?? "all",
      filter.kind ?? "all",
      filter.page,
      filter.pageSize ?? 0,
    ] as const,
  bookmarkStatus: (kind: BookmarkKind, targetId: string) =>
    ["student-tools", "bookmarks", "status", kind, targetId] as const,
  notes: () => ["student-tools", "notes"] as const,
  noteList: (filter: NoteFilter) =>
    [
      "student-tools",
      "notes",
      "list",
      filter.classId ?? "all",
      filter.page,
      filter.pageSize ?? 0,
    ] as const,
  note: (itemId: string) => ["student-tools", "notes", "one", itemId] as const,
};

export function useMyBookmarks(filter: BookmarkFilter) {
  return useQuery({
    queryKey: studentToolKeys.bookmarkList(filter),
    queryFn: ({ signal }) => listMyBookmarks(apiClient, filter, { signal }),
    placeholderData: keepPreviousData,
    staleTime: 0,
  });
}

export function useBookmarkStatus(kind: BookmarkKind, targetId: string) {
  return useQuery({
    queryKey: studentToolKeys.bookmarkStatus(kind, targetId),
    queryFn: ({ signal }) => getBookmarkStatus(apiClient, kind, targetId, { signal }),
    staleTime: 0,
  });
}

/** Adds or removes a bookmark; the status and the lists are reloaded either way. */
export function useToggleBookmark(kind: BookmarkKind, targetId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (bookmarked: boolean) => {
      if (bookmarked) await removeBookmark(apiClient, kind, targetId);
      else await addBookmark(apiClient, kind, targetId);
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: studentToolKeys.bookmarks() }),
  });
}

/** Removes a bookmark from the list pages, by its id (a placeholder of a class no longer approved included). */
export function useRemoveBookmark() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (bookmarkId: string) => removeBookmarkById(apiClient, bookmarkId),
    onSettled: () => queryClient.invalidateQueries({ queryKey: studentToolKeys.bookmarks() }),
  });
}

export function useMyNotes(filter: NoteFilter) {
  return useQuery({
    queryKey: studentToolKeys.noteList(filter),
    queryFn: ({ signal }) => listMyNotes(apiClient, filter, { signal }),
    placeholderData: keepPreviousData,
    staleTime: 0,
  });
}

/** The Student's note on a lesson; no note yet is `null` (the API's `204`). */
export function useMyNote(itemId: string) {
  return useQuery({
    queryKey: studentToolKeys.note(itemId),
    queryFn: ({ signal }) => getMyNote(apiClient, itemId, { signal }),
    staleTime: 0,
  });
}

/** Saves the note (written to the cache); the note lists are reloaded. */
export function useSaveNote(itemId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: { body: string; version: number | null }) =>
      saveMyNote(apiClient, itemId, input),
    onSuccess: (note: StudentNote) => queryClient.setQueryData(studentToolKeys.note(itemId), note),
    onSettled: () =>
      queryClient.invalidateQueries({ queryKey: [...studentToolKeys.notes(), "list"] }),
  });
}

/** Deletes a note from the lists by its own id (also a placeholder); the lesson's cached note, if known, becomes none. */
export function useDeleteNoteById() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (note: { id: string; itemId: string | null }) =>
      deleteMyNoteById(apiClient, note.id),
    onSuccess: (_: void, note: { id: string; itemId: string | null }) => {
      if (note.itemId) queryClient.setQueryData(studentToolKeys.note(note.itemId), null);
    },
    onSettled: () =>
      queryClient.invalidateQueries({ queryKey: [...studentToolKeys.notes(), "list"] }),
  });
}

/** Deletes the note on a lesson for good (from the lesson's note panel); the note views are reloaded. */
export function useDeleteNote() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (itemId: string) => deleteMyNote(apiClient, itemId),
    onSuccess: (_: void, itemId: string) =>
      queryClient.setQueryData(studentToolKeys.note(itemId), null),
    onSettled: () =>
      queryClient.invalidateQueries({ queryKey: [...studentToolKeys.notes(), "list"] }),
  });
}
