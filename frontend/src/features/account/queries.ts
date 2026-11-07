"use client";

import { useQuery } from "@tanstack/react-query";

import { meQueryKey } from "@/features/auth/queries";
import { apiClient } from "@/lib/api/client";
import { listMySessions } from "@/services/me";

/**
 * The signed-in user's active sessions (S1.7d). Fetched in the browser only, through the
 * authenticated `apiClient`: the IP addresses and user agents they contain are never part of
 * server-rendered HTML, a URL or a shared cache. Under `["me", …]`, so sign-in and sign-out (which
 * clear the whole cache) drop it as well.
 */
export const sessionsQueryKey = [...meQueryKey, "sessions"] as const;

export function useMySessions() {
  return useQuery({
    queryKey: sessionsQueryKey,
    queryFn: ({ signal }) => listMySessions(apiClient, { signal }),
  });
}
