"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";

import {
  getMySubject,
  listMyChapters,
  listMyClasses,
  listMySubjects,
  listMyTopics,
} from "@/features/student-academic/api";
import { apiClient } from "@/lib/api/client";

/**
 * Student browsing data in the browser (C.1c). Read-only; sign-in and sign-out clear the whole query
 * cache, and the shared defaults retry only transient failures (a 4xx is final; a `401` that survives
 * the refresh ends the session and returns to the sign-in page). A chapter's topics are loaded only
 * when the Student opens that chapter (chapter-level loading).
 */
export const studentAcademicKeys = {
  all: ["student-academic"] as const,
  classes: () => ["student-academic", "classes"] as const,
  subjects: (classId: string, page: number) =>
    ["student-academic", "subjects", classId, page] as const,
  subject: (subjectId: string) => ["student-academic", "subject", subjectId] as const,
  chapters: (subjectId: string, page: number) =>
    ["student-academic", "chapters", subjectId, page] as const,
  topics: (chapterId: string, page: number) =>
    ["student-academic", "topics", chapterId, page] as const,
};

export function useMyClasses() {
  return useQuery({
    queryKey: studentAcademicKeys.classes(),
    queryFn: ({ signal }) => listMyClasses(apiClient, { signal }),
  });
}

export function useMySubjects(classId: string, page: number) {
  return useQuery({
    queryKey: studentAcademicKeys.subjects(classId, page),
    queryFn: ({ signal }) => listMySubjects(apiClient, classId, page, { signal }),
    placeholderData: keepPreviousData,
  });
}

export function useMySubject(subjectId: string) {
  return useQuery({
    queryKey: studentAcademicKeys.subject(subjectId),
    queryFn: ({ signal }) => getMySubject(apiClient, subjectId, { signal }),
  });
}

export function useMyChapters(subjectId: string, page: number, enabled = true) {
  return useQuery({
    queryKey: studentAcademicKeys.chapters(subjectId, page),
    queryFn: ({ signal }) => listMyChapters(apiClient, subjectId, page, { signal }),
    placeholderData: keepPreviousData,
    enabled,
  });
}

export function useMyTopics(chapterId: string, page: number, enabled: boolean) {
  return useQuery({
    queryKey: studentAcademicKeys.topics(chapterId, page),
    queryFn: ({ signal }) => listMyTopics(apiClient, chapterId, page, { signal }),
    placeholderData: keepPreviousData,
    enabled,
  });
}
