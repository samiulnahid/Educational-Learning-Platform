"use client";

import { type QueryClient, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import { listPermissions, listRoles, updateRolePermissions } from "@/features/roles/api";
import { apiClient } from "@/lib/api/client";
import { CLIENT_ERROR_CODES, isApiError } from "@/lib/api/errors";
import { isSessionEnded } from "@/lib/auth/session-ended";

/**
 * Role and permission data in the browser (S2.2). Sign-in and sign-out clear the whole query cache,
 * so nothing outlives a session. Mutations are never retried automatically (query-client defaults).
 */
export const rolesQueryKey = ["roles"] as const;
export const permissionsQueryKey = ["permissions"] as const;

export function useRoles() {
  return useQuery({
    queryKey: rolesQueryKey,
    queryFn: ({ signal }) => listRoles(apiClient, { signal }),
  });
}

export function usePermissions() {
  return useQuery({
    queryKey: permissionsQueryKey,
    queryFn: ({ signal }) => listPermissions(apiClient, { signal }),
  });
}

/** Marks the role data stale, so the page shows the server's state after a save (decision D5). */
export function reloadRoles(queryClient: QueryClient): Promise<void> {
  return queryClient.invalidateQueries({ queryKey: rolesQueryKey });
}

export type SaveRolePermissionsVariables = {
  roleId: string;
  /** The complete new set, built with `buildPermissionSet`. */
  permissions: readonly string[];
};

/**
 * Whether a failed save may still have been committed: no answer (network failure, abort), a 5xx, or
 * an unusable answer. Only the reloaded server state tells (S2.2c). A 4xx answer is a refusal.
 */
export function isUncertainOutcome(error: unknown): boolean {
  if (!isApiError(error)) return true;
  return (
    error.isNetworkError || error.status >= 500 || error.code === CLIENT_ERROR_CODES.invalidResponse
  );
}

/** A `400` or `422` refusal can mean this page's catalog is out of date: reload it as well. */
export function catalogMayBeStale(error: unknown): boolean {
  return isApiError(error) && (error.status === 400 || error.status === 422);
}

/**
 * After a save, whatever its outcome (decision P8): reload the roles, plus the catalog after a
 * `400`/`422`. Nothing is reloaded when the session ended (the page is leaving for the login page).
 * Failed reloads do not throw: the page keeps the last valid data and pauses saving.
 */
export async function reloadAfterSave(queryClient: QueryClient, error?: unknown): Promise<void> {
  if (isSessionEnded(error)) return;
  await Promise.all([
    reloadRoles(queryClient),
    ...(catalogMayBeStale(error)
      ? [queryClient.invalidateQueries({ queryKey: permissionsQueryKey })]
      : []),
  ]);
}

/**
 * Saves one role's complete permission set (`PUT`, never retried automatically). The mutation stays
 * pending until the reload has finished, so the card never shows an outdated state in between.
 */
export function useSaveRolePermissions() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ roleId, permissions }: SaveRolePermissionsVariables) =>
      updateRolePermissions(apiClient, roleId, permissions),
    onSettled: (_role, error) => reloadAfterSave(queryClient, error ?? undefined),
  });
}
