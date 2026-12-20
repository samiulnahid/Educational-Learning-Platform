"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  getMyMistakeSummary,
  getRevision,
  listMyMistakes,
  type MistakeStatusFilter,
  startRevision,
  submitRevision,
} from "@/features/student-mistakes/api";
import type { RevisionAttempt } from "@/features/student-mistakes/schemas";
import { apiClient } from "@/lib/api/client";

/**
 * Mistake and revision data in the browser (L8a). Sign-in and sign-out clear the whole query cache. Every view is
 * reloaded when it is opened again (`staleTime: 0`): a test result just released, a mistake just resolved or a class
 * just revoked is never shown from a stale copy. Starting or submitting a revision reloads the mistake views.
 */
export const mistakeKeys = {
  all: ["student-mistakes"] as const,
  summary: () => ["student-mistakes", "summary"] as const,
  list: (classId: string, status: MistakeStatusFilter, page: number) =>
    ["student-mistakes", "list", classId, status ?? "all", page] as const,
  revision: (id: string) => ["student-mistakes", "revision", id] as const,
};

export function useMyMistakeSummary() {
  return useQuery({
    queryKey: mistakeKeys.summary(),
    queryFn: ({ signal }) => getMyMistakeSummary(apiClient, { signal }),
    staleTime: 0,
  });
}

export function useMyMistakes(classId: string, status: MistakeStatusFilter, page: number) {
  return useQuery({
    queryKey: mistakeKeys.list(classId, status, page),
    queryFn: ({ signal }) => listMyMistakes(apiClient, { classId, status, page }, { signal }),
    placeholderData: keepPreviousData,
    staleTime: 0,
  });
}

export function useRevision(id: string) {
  return useQuery({
    queryKey: mistakeKeys.revision(id),
    queryFn: ({ signal }) => getRevision(apiClient, id, { signal }),
    staleTime: 0,
  });
}

/** Starting answers the attempt; it goes into the cache so its page opens without another read. */
export function useStartRevision() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: { classId: string; questionCount: number }) =>
      startRevision(apiClient, input),
    onSuccess: (attempt: RevisionAttempt) =>
      queryClient.setQueryData(mistakeKeys.revision(attempt.id), attempt),
    onSettled: () => queryClient.invalidateQueries({ queryKey: mistakeKeys.summary() }),
  });
}

/** Submitting answers the graded attempt (written to the cache); the mistake views are reloaded. */
export function useSubmitRevision() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (variables: { id: string; answers: { position: number; optionIds: string[] }[] }) =>
      submitRevision(apiClient, variables.id, variables.answers),
    onSuccess: (attempt: RevisionAttempt) =>
      queryClient.setQueryData(mistakeKeys.revision(attempt.id), attempt),
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: ["student-mistakes", "summary"] });
      return queryClient.invalidateQueries({ queryKey: ["student-mistakes", "list"] });
    },
  });
}
