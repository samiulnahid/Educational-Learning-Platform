"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import type { AnchorKind } from "@/features/content/api";
import {
  claimGradingAttempt,
  createTest,
  getGradingAttempt,
  getTestAttempt,
  getTestGrading,
  gradeCqPart,
  listCandidates,
  listMyTests,
  listMyUpcomingTests,
  listTests,
  releaseTestResults,
  runTestAction,
  setReservation,
  setTestPreview,
  startTestAttempt,
  submitTestAttempt,
  type TestAction,
  type TestInput,
  unassignGradingAttempt,
  updateTest,
} from "@/features/test/api";
import type { TestAttempt } from "@/features/test/schemas";
import { apiClient } from "@/lib/api/client";

/**
 * Test data in the browser (L6.1). Mutations are never retried automatically; after every admin write, whatever its
 * outcome, every test view is reloaded, so none keeps a stale token (the API refuses stale ones with 409). An attempt's
 * answers are saved by the attempt page itself (one request per question, in order; see timing.ts).
 */
export const testKeys = {
  all: ["test"] as const,
  list: (anchorKind: AnchorKind, anchorId: string, page: number) =>
    ["test", "list", anchorKind, anchorId, page] as const,
  candidates: (anchorKind: AnchorKind, anchorId: string) =>
    ["test", "candidates", anchorKind, anchorId] as const,
  mine: (anchorKind: AnchorKind, anchorId: string, page: number) =>
    ["test", "mine", anchorKind, anchorId, page] as const,
  upcoming: (pageSize: number) => ["test", "upcoming", pageSize] as const,
  attempt: (id: string) => ["test", "attempt", id] as const,
  grading: (testId: string) => ["test", "grading", testId] as const,
  gradingAttempt: (attemptId: string) => ["test", "grading-attempt", attemptId] as const,
};

export function useTests(anchorKind: AnchorKind, anchorId: string, page: number) {
  return useQuery({
    queryKey: testKeys.list(anchorKind, anchorId, page),
    queryFn: ({ signal }) => listTests(apiClient, anchorKind, anchorId, page, { signal }),
    placeholderData: keepPreviousData,
  });
}

export function useTestCandidates(anchorKind: AnchorKind, anchorId: string, enabled: boolean) {
  return useQuery({
    queryKey: testKeys.candidates(anchorKind, anchorId),
    queryFn: ({ signal }) => listCandidates(apiClient, anchorKind, anchorId, { signal }),
    enabled,
  });
}

function useTestMutation<TVariables, TResult>(
  mutationFn: (variables: TVariables) => Promise<TResult>,
) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn,
    onSettled: () => queryClient.invalidateQueries({ queryKey: testKeys.all }),
  });
}

export const useCreateTest = () =>
  useTestMutation((variables: TestInput & { anchorKind: AnchorKind; anchorId: string }) =>
    createTest(apiClient, variables),
  );

export const useUpdateTest = () =>
  useTestMutation((variables: TestInput & { id: string; version: string }) =>
    updateTest(apiClient, variables.id, variables),
  );

export const useTestAction = () =>
  useTestMutation((variables: { id: string; action: TestAction; version: string }) =>
    runTestAction(apiClient, variables.id, variables.action, variables.version),
  );

export const useSetTestPreview = () =>
  useTestMutation((variables: { id: string; preview: boolean; version: string }) =>
    setTestPreview(apiClient, variables.id, variables),
  );

/** Reserving or releasing changes the practice pool too, so the quiz views are reloaded as well. */
export function useSetReservation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (variables: { itemId: string; reserved: boolean }) =>
      setReservation(apiClient, variables.itemId, variables.reserved),
    onSettled: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: testKeys.all }),
        queryClient.invalidateQueries({ queryKey: ["quiz"] }),
      ]),
  });
}

/** L6.3: the explicit release of a CQ test's results; every test view is reloaded (like every admin write). */
export const useReleaseTestResults = () =>
  useTestMutation((variables: { id: string; version: string }) =>
    releaseTestResults(apiClient, variables.id, variables.version),
  );

// ---- Grading (L6.3). Every grading write reloads every test view (queues, counts and release state). ----

export function useTestGrading(testId: string, enabled: boolean) {
  return useQuery({
    queryKey: testKeys.grading(testId),
    queryFn: ({ signal }) => getTestGrading(apiClient, testId, { signal }),
    enabled,
  });
}

export function useGradingAttempt(attemptId: string | undefined) {
  return useQuery({
    queryKey: testKeys.gradingAttempt(attemptId ?? ""),
    queryFn: ({ signal }) => getGradingAttempt(apiClient, attemptId ?? "", { signal }),
    enabled: Boolean(attemptId),
    refetchOnWindowFocus: false,
  });
}

export const useClaimGradingAttempt = () =>
  useTestMutation((attemptId: string) => claimGradingAttempt(apiClient, attemptId));

export const useUnassignGradingAttempt = () =>
  useTestMutation((attemptId: string) => unassignGradingAttempt(apiClient, attemptId));

export const useGradeCqPart = () =>
  useTestMutation(
    (variables: { attemptId: string; partId: string; marks: number; comment: string | null }) =>
      gradeCqPart(apiClient, variables.attemptId, variables.partId, variables),
  );

// ---- Student ----

export function useMyTests(anchorKind: AnchorKind, anchorId: string, page: number) {
  return useQuery({
    queryKey: testKeys.mine(anchorKind, anchorId, page),
    queryFn: ({ signal }) => listMyTests(apiClient, anchorKind, anchorId, page, { signal }),
    placeholderData: keepPreviousData,
  });
}

/** L9a: the upcoming tests across the approved classes (reloaded whenever the dashboard is opened). */
export function useMyUpcomingTests(pageSize: number) {
  return useQuery({
    queryKey: testKeys.upcoming(pageSize),
    queryFn: ({ signal }) => listMyUpcomingTests(apiClient, 1, pageSize, { signal }),
    staleTime: 0,
  });
}

/** Read with the time it arrived, so the countdown can correct for the browser clock (timing.ts). */
export function useTestAttempt(id: string) {
  return useQuery({
    queryKey: testKeys.attempt(id),
    queryFn: async ({ signal }) => ({
      attempt: await getTestAttempt(apiClient, id, { signal }),
      receivedAt: Date.now(),
    }),
    // Never refetched in the background while answering: the page asks again when it needs to.
    refetchOnWindowFocus: false,
  });
}

const cached = (attempt: TestAttempt) => ({ attempt, receivedAt: Date.now() });

/** Starting answers the attempt; it goes into the cache so its page opens without another read. */
export function useStartTestAttempt() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (testId: string) => startTestAttempt(apiClient, testId),
    onSuccess: (attempt: TestAttempt) =>
      queryClient.setQueryData(testKeys.attempt(attempt.id), cached(attempt)),
    onSettled: () => queryClient.invalidateQueries({ queryKey: ["test", "mine"] }),
  });
}

/** Submitting answers the finished attempt (written to the cache); the lists are reloaded. */
export function useSubmitTestAttempt() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => submitTestAttempt(apiClient, id),
    onSuccess: (attempt: TestAttempt) =>
      queryClient.setQueryData(testKeys.attempt(attempt.id), cached(attempt)),
    onSettled: (_result, _error, id) => {
      void queryClient.invalidateQueries({ queryKey: ["test", "mine"] });
      return queryClient.invalidateQueries({ queryKey: testKeys.attempt(id) });
    },
  });
}
