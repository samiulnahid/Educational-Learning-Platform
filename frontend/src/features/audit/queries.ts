"use client";

import { useQuery } from "@tanstack/react-query";

import { type AuditListRequest, getAuditLog, listAuditLogs } from "@/features/audit/api";
import { apiClient } from "@/lib/api/client";

/**
 * Audit-log data in the browser (S2.4). Read-only. Sign-in and sign-out clear the whole query
 * cache, so nothing outlives a session. A page is cached by its filters, size and cursor, so going
 * back to a page already seen does not wait for the server again (within the default stale time).
 */
export const auditLogsQueryKey = ["audit-logs"] as const;

export function auditLogPageQueryKey({ filters, pageSize, cursor }: AuditListRequest) {
  return [...auditLogsQueryKey, "page", filters, pageSize, cursor ?? null] as const;
}

export function auditLogQueryKey(id: string) {
  return [...auditLogsQueryKey, "detail", id] as const;
}

export function useAuditLogPage(request: AuditListRequest) {
  return useQuery({
    queryKey: auditLogPageQueryKey(request),
    queryFn: ({ signal }) => listAuditLogs(apiClient, request, { signal }),
  });
}

/** One event's details; nothing is fetched while `id` is undefined. */
export function useAuditLog(id: string | undefined) {
  return useQuery({
    queryKey: auditLogQueryKey(id ?? ""),
    queryFn: ({ signal }) => getAuditLog(apiClient, id!, { signal }),
    enabled: id !== undefined,
  });
}
