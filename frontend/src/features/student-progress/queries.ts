"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";

import {
  type AttemptKindFilter,
  getMyClassProgress,
  getMyProgress,
  listMyAttempts,
} from "@/features/student-progress/api";
import { apiClient } from "@/lib/api/client";

/**
 * Progress data in the browser (L7a). Read-only; sign-in and sign-out clear the whole query cache, and the shared
 * defaults retry only transient failures. Every view is reloaded when it is opened again (`staleTime: 0`), so a result
 * that was just released or a class that was just revoked is never shown from a stale copy.
 */
export const progressKeys = {
  all: ["student-progress"] as const,
  summary: () => ["student-progress", "summary"] as const,
  classProgress: (classId: string) => ["student-progress", "class", classId] as const,
  attempts: (kind: AttemptKindFilter, classId: string | null, page: number) =>
    ["student-progress", "attempts", kind ?? "all", classId ?? "all", page] as const,
};

export function useMyProgress() {
  return useQuery({
    queryKey: progressKeys.summary(),
    queryFn: ({ signal }) => getMyProgress(apiClient, { signal }),
    staleTime: 0,
  });
}

export function useMyClassProgress(classId: string | null) {
  return useQuery({
    queryKey: progressKeys.classProgress(classId ?? ""),
    queryFn: ({ signal }) => getMyClassProgress(apiClient, classId!, { signal }),
    enabled: classId !== null,
    staleTime: 0,
  });
}

export function useMyAttempts(kind: AttemptKindFilter, classId: string | null, page: number) {
  return useQuery({
    queryKey: progressKeys.attempts(kind, classId, page),
    queryFn: ({ signal }) => listMyAttempts(apiClient, { kind, classId, page }, { signal }),
    placeholderData: keepPreviousData,
    staleTime: 0,
  });
}
