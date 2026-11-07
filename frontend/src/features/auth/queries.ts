"use client";

import { useQuery } from "@tanstack/react-query";

import { apiClient } from "@/lib/api/client";
import { getMe } from "@/services/me";
import type { CurrentUser } from "@/services/auth";

/** The current user's query key. Cleared on sign-in and sign-out (with the whole cache). */
export const meQueryKey = ["me"] as const;

/**
 * The signed-in user in the browser, seeded with the server's `GET /me` result (panel layouts), so
 * no extra request is made on page load. Refetched when stale on window focus: a session that ended
 * meanwhile then leads back to the login page (query client `onSessionEnded`).
 */
export function useCurrentUser(initialUser: CurrentUser) {
  return useQuery({
    queryKey: meQueryKey,
    queryFn: ({ signal }) => getMe(apiClient, { signal }),
    initialData: initialUser,
  });
}
