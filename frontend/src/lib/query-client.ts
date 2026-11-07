import { MutationCache, QueryCache, QueryClient } from "@tanstack/react-query";

import { CLIENT_ERROR_CODES, isApiError } from "@/lib/api/errors";
import { isSessionEnded } from "@/lib/auth/session-ended";

/** Retries of a failed query (network failures and 5xx only), on top of the API client's own. */
export const QUERY_MAX_RETRIES = 2;

export type QueryClientOptions = {
  /** Called when a query or mutation fails because the session ended (S1.7b: back to login). */
  onSessionEnded?: () => void;
};

/**
 * TanStack Query defaults (frontend-architecture §4):
 * - Queries retry only transient failures (no response, 5xx), at most `QUERY_MAX_RETRIES` times.
 *   A 4xx is final: a `401` has already had its one refresh in the API client, so retrying it
 *   would only repeat that.
 * - Mutations are never retried automatically: a state change is sent again only by the user.
 * - A `401` that survives the refresh means the session ended: `onSessionEnded` (not for a failed
 *   sign-in, `auth.invalid_credentials`).
 */
export function createQueryClient({ onSessionEnded }: QueryClientOptions = {}): QueryClient {
  const onError = (error: unknown) => {
    if (isSessionEnded(error)) onSessionEnded?.();
  };
  return new QueryClient({
    queryCache: new QueryCache({ onError }),
    mutationCache: new MutationCache({ onError }),
    defaultOptions: {
      queries: {
        staleTime: 30_000,
        retry: (failureCount, error) => failureCount < QUERY_MAX_RETRIES && isTransient(error),
      },
      mutations: { retry: false },
    },
  });
}

function isTransient(error: unknown): boolean {
  if (!isApiError(error)) return false;
  if (error.code === CLIENT_ERROR_CODES.aborted) return false;
  return error.isNetworkError || error.status >= 500;
}
