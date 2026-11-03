import "server-only";

import { getServerEnv } from "@/config/env.server";
import { createApiClient } from "@/lib/api/client";

/**
 * Client for Server Components, Route Handlers and Server Actions. It calls the API through
 * `API_INTERNAL_URL` when set (a private network address), otherwise `NEXT_PUBLIC_API_BASE_URL`.
 *
 * Integration point: the authentication module adds a `defaultHeaders` callback here that forwards
 * the incoming request's session (see docs/architecture/system-overview.md §7.2).
 */
export const serverApiClient = createApiClient({
  baseUrl: () => getServerEnv().apiBaseUrl,
});
