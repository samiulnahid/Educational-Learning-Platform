"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  type AccountQuery,
  getAccount,
  getClassAccess,
  listAccounts,
  replaceClassAccess,
} from "@/features/class-access/api";
import { apiClient } from "@/lib/api/client";
import { CLIENT_ERROR_CODES, isApiError } from "@/lib/api/errors";
import { isSessionEnded } from "@/lib/auth/session-ended";

/**
 * Class-access data in the browser (S4.4). Sign-in and sign-out clear the whole query cache, so
 * nothing outlives a session. Saves are never retried automatically (query-client defaults).
 */
export const classAccessKeys = {
  all: ["class-access"] as const,
  accounts: (query: AccountQuery) => ["class-access", "accounts", query] as const,
  account: (id: string) => ["class-access", "account", id] as const,
  access: (id: string) => ["class-access", "access", id] as const,
};

export function useAccounts(query: AccountQuery) {
  return useQuery({
    queryKey: classAccessKeys.accounts(query),
    queryFn: ({ signal }) => listAccounts(apiClient, query, { signal }),
    placeholderData: keepPreviousData,
  });
}

export function useAccount(id: string) {
  return useQuery({
    queryKey: classAccessKeys.account(id),
    queryFn: ({ signal }) => getAccount(apiClient, id, { signal }),
  });
}

export function useClassAccess(id: string) {
  return useQuery({
    queryKey: classAccessKeys.access(id),
    queryFn: ({ signal }) => getClassAccess(apiClient, id, { signal }),
  });
}

/**
 * Whether a failed save may still have been committed: no answer (network failure, abort), a 5xx, or
 * an unusable answer. Only the reloaded server state tells. A 4xx answer is a refusal.
 */
export function isUncertainOutcome(error: unknown): boolean {
  if (!isApiError(error)) return true;
  return (
    error.isNetworkError || error.status >= 500 || error.code === CLIENT_ERROR_CODES.invalidResponse
  );
}

export type SaveClassAccessVariables = { userId: string; classIds: readonly string[] };

/**
 * Saves an account's complete class set (`PUT`, never retried automatically). Afterwards, whatever
 * the outcome, the account's class access and details are reloaded (as Roles decision P8), so the
 * page shows the server's state; nothing is reloaded when the session ended. The mutation stays
 * pending until the reload has finished.
 */
export function useSaveClassAccess() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ userId, classIds }: SaveClassAccessVariables) =>
      replaceClassAccess(apiClient, userId, classIds),
    onSettled: async (_access, error, { userId }) => {
      if (isSessionEnded(error)) return;
      await Promise.all([
        queryClient.invalidateQueries({ queryKey: classAccessKeys.access(userId) }),
        queryClient.invalidateQueries({ queryKey: classAccessKeys.account(userId) }),
      ]);
    },
  });
}
