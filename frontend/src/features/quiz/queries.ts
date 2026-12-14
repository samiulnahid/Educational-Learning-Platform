"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import type { AnchorKind } from "@/features/content/api";
import {
  createQuiz,
  getAttempt,
  listMyQuizzes,
  listQuizzes,
  type QuizAction,
  type QuizRuleInput,
  type QuizTextInput,
  runQuizAction,
  setQuizPreview,
  startAttempt,
  submitAttempt,
  updateQuiz,
} from "@/features/quiz/api";
import type { QuizAttempt } from "@/features/quiz/schemas";
import { apiClient } from "@/lib/api/client";

/**
 * Quiz data in the browser (L5). Mutations are never retried automatically; after every admin write, whatever its
 * outcome, every quiz view is reloaded, so none keeps a stale token (the API refuses stale ones with 409).
 */
export const quizKeys = {
  all: ["quiz"] as const,
  list: (anchorKind: AnchorKind, anchorId: string, page: number) =>
    ["quiz", "list", anchorKind, anchorId, page] as const,
  mine: (anchorKind: AnchorKind, anchorId: string, page: number) =>
    ["quiz", "mine", anchorKind, anchorId, page] as const,
  attempt: (id: string) => ["quiz", "attempt", id] as const,
};

export function useQuizzes(anchorKind: AnchorKind, anchorId: string, page: number) {
  return useQuery({
    queryKey: quizKeys.list(anchorKind, anchorId, page),
    queryFn: ({ signal }) => listQuizzes(apiClient, anchorKind, anchorId, page, { signal }),
    placeholderData: keepPreviousData,
  });
}

function useQuizMutation<TVariables, TResult>(
  mutationFn: (variables: TVariables) => Promise<TResult>,
) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn,
    onSettled: () => queryClient.invalidateQueries({ queryKey: quizKeys.all }),
  });
}

export const useCreateQuiz = () =>
  useQuizMutation(
    (variables: {
      anchorKind: AnchorKind;
      anchorId: string;
      translations: QuizTextInput[];
      rules: QuizRuleInput[];
    }) => createQuiz(apiClient, variables),
  );

export const useUpdateQuiz = () =>
  useQuizMutation(
    (variables: {
      id: string;
      version: string;
      translations: QuizTextInput[];
      rules: QuizRuleInput[];
    }) => updateQuiz(apiClient, variables.id, variables),
  );

export const useQuizAction = () =>
  useQuizMutation((variables: { id: string; action: QuizAction; version: string }) =>
    runQuizAction(apiClient, variables.id, variables.action, variables.version),
  );

export const useSetQuizPreview = () =>
  useQuizMutation((variables: { id: string; preview: boolean; version: string }) =>
    setQuizPreview(apiClient, variables.id, variables),
  );

// ---- Student ----

export function useMyQuizzes(anchorKind: AnchorKind, anchorId: string, page: number) {
  return useQuery({
    queryKey: quizKeys.mine(anchorKind, anchorId, page),
    queryFn: ({ signal }) => listMyQuizzes(apiClient, anchorKind, anchorId, page, { signal }),
    placeholderData: keepPreviousData,
  });
}

export function useAttempt(id: string) {
  return useQuery({
    queryKey: quizKeys.attempt(id),
    queryFn: ({ signal }) => getAttempt(apiClient, id, { signal }),
  });
}

/** Starting answers the attempt; it goes into the cache so its page opens without another read. */
export function useStartAttempt() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (quizId: string) => startAttempt(apiClient, quizId),
    onSuccess: (attempt: QuizAttempt) =>
      queryClient.setQueryData(quizKeys.attempt(attempt.id), attempt),
    onSettled: () => queryClient.invalidateQueries({ queryKey: ["quiz", "mine"] }),
  });
}

/** Submitting answers the graded attempt (written to the cache); the lists are reloaded for the latest result. */
export function useSubmitAttempt() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (variables: { id: string; answers: { position: number; optionIds: string[] }[] }) =>
      submitAttempt(apiClient, variables.id, variables.answers),
    onSuccess: (attempt: QuizAttempt) =>
      queryClient.setQueryData(quizKeys.attempt(attempt.id), attempt),
    onSettled: (_result, _error, variables) => {
      void queryClient.invalidateQueries({ queryKey: ["quiz", "mine"] });
      return queryClient.invalidateQueries({ queryKey: quizKeys.attempt(variables.id) });
    },
  });
}
