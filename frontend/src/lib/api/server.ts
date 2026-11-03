import "server-only";

import { getServerEnv } from "@/config/env.server";
import { createApiClient } from "@/lib/api/client";

/**
 * Client for Server Components, Route Handlers and Server Actions. It calls the API through
 * `API_INTERNAL_URL` (the private network address), never the public URL.
 *
 * Integration point: the authentication module adds a `defaultHeaders` callback here that forwards
 * the incoming request's session (see docs/architecture/system-overview.md §7.2).
 */
export const serverApiClient = createApiClient({
  baseUrl: () => getServerEnv().API_INTERNAL_URL,
});
