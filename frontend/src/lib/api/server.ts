import "server-only";

import { getLocale } from "next-intl/server";

import { getServerEnv } from "@/config/env.server";
import { createApiClient } from "@/lib/api/client";

/**
 * Client for Server Components, Route Handlers and Server Actions. It calls the API through
 * `API_INTERNAL_URL` when set (a private network address), otherwise `NEXT_PUBLIC_API_BASE_URL`.
 *
 * `Accept-Language` is the language of the page being rendered, so API messages match the interface.
 *
 * Integration point: the authentication module adds the forwarded session to `defaultHeaders`
 * (see docs/architecture/system-overview.md §7.2).
 */
export const serverApiClient = createApiClient({
  baseUrl: () => getServerEnv().apiBaseUrl,
  defaultHeaders: async () => ({ "Accept-Language": await getLocale() }),
});
