import "server-only";

import { cookies } from "next/headers";
import { connection } from "next/server";
import { getLocale } from "next-intl/server";

import { getServerEnv } from "@/config/env.server";
import { type ApiRequestOptions, createApiClient } from "@/lib/api/client";
import { ACCESS_TOKEN_COOKIE } from "@/lib/auth/constants";
import { accessTokenCookieHeader } from "@/lib/auth/forwarded-cookie";

/**
 * Clients for Server Components, Route Handlers and Server Actions. They call the API through
 * `API_INTERNAL_URL` when set (a private network address), otherwise `NEXT_PUBLIC_API_BASE_URL`.
 *
 * `Accept-Language` is the language of the page being rendered, so API messages match the interface.
 */

/** Anonymous calls (public endpoints): no cookies are forwarded. */
export const serverApiClient = createApiClient({
  baseUrl: () => getServerEnv().apiBaseUrl,
  defaultHeaders: async () => ({ "Accept-Language": await getLocale() }),
});

/** Options of an authenticated server read: never cacheable, so no `cache` or `next` options. */
export type AuthenticatedReadOptions = Omit<
  ApiRequestOptions,
  "method" | "body" | "cache" | "next"
>;

/** Read-only by type: server-side calls are reads, state changes go through the browser client with CSRF. */
export type AuthenticatedReadClient = {
  get<T>(path: string, options?: AuthenticatedReadOptions): Promise<T>;
};

const authenticatedClient = createApiClient({
  baseUrl: () => getServerEnv().apiBaseUrl,
  defaultHeaders: async () => {
    const headers: Record<string, string> = { "Accept-Language": await getLocale() };
    // Only the access token, only when well-formed (see accessTokenCookieHeader).
    const cookie = accessTokenCookieHeader((await cookies()).get(ACCESS_TOKEN_COOKIE)?.value);
    if (cookie) headers.Cookie = cookie;
    return headers;
  },
});

/**
 * Authenticated reads during server rendering, e.g. `GET /api/v1/me` in panel layouts (S1.7b).
 * Forwards the incoming request's `lp_at` cookie, and every call is `cache: "no-store"`: a response
 * for one user is never stored by the Next.js data cache or shared with another request. Responses
 * are API DTOs (never tokens); a `401` here means the browser must refresh (see browser-auth).
 */
export const authenticatedServerApiClient: AuthenticatedReadClient = {
  // Only these options are passed on, so no caller (not even through a cast) can make it cacheable.
  // A caller's own Cookie header is dropped: only the access token above is ever forwarded.
  get: async <T>(path: string, options: AuthenticatedReadOptions = {}) => {
    // Request time only: during any prerender (build, or Next's runtime prerender for prefetches)
    // `connection()` never resolves, so no per-user read, cookie access or per-request value (the
    // correlation id) happens while prerendering. At request time it resolves immediately.
    await connection();
    const headers = new Headers(options.headers);
    headers.delete("Cookie");
    return authenticatedClient.get<T>(path, {
      query: options.query,
      headers,
      signal: options.signal,
      cache: "no-store",
    });
  },
};
