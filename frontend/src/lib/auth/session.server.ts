import "server-only";

import { cache } from "react";
import { headers } from "next/headers";
import { notFound, redirect } from "next/navigation";
import { getLocale } from "next-intl/server";

import type { Locale } from "@/i18n/locales";
import { isApiError } from "@/lib/api/errors";
import { authenticatedServerApiClient } from "@/lib/api/server";
import { loginUrl, RETURN_TO_HEADER, validateReturnTo } from "@/lib/auth/return-to";
import { hasPermission } from "@/lib/auth/permissions";
import { canAccessPanel, homePathFor, isRole, type PanelArea } from "@/lib/auth/roles";
import { getMe } from "@/services/me";
import type { CurrentUser } from "@/services/auth";

/**
 * Server-side session checks for panel layouts (S1.7b, security-zone S1-G).
 *
 * These decide what to RENDER, never what a user may DO: every API call is authorized by the API
 * itself. They read cookies, so the calling layout renders per request: under Cache Components it
 * sits inside the `[locale]/loading.tsx` Suspense boundary, and the read is `no-store`.
 */

/**
 * The signed-in user from `GET /api/v1/me` (forwarding only `lp_at`, `no-store`), or `null` when the
 * API answers `401`. Any other failure (API unreachable, 5xx) is thrown to the route's error
 * boundary: an outage must not look like a sign-out. Deduplicated per request.
 */
export const getCurrentUser = cache(async (): Promise<CurrentUser | null> => {
  try {
    return await getMe(authenticatedServerApiClient);
  } catch (error) {
    if (isApiError(error) && error.status === 401) return null;
    throw error;
  }
});

/**
 * The signed-in user, when their role may open `area`. Otherwise it redirects:
 * - no valid session → the localized login page with the validated return path and `resume=0`
 *   (the server cannot refresh, and an access cookie the API rejects means the session ended, so the
 *   login page shows the form instead of resuming: no redirect loop);
 * - another role → that role's own panel home.
 * Server Components never set cookies; the browser refreshes the session itself (login page).
 */
export async function requirePanel(area: PanelArea): Promise<CurrentUser> {
  const user = await getCurrentUser();
  if (!user) {
    // Always a supported language: the request configuration (i18n/request.ts) 404s otherwise.
    const locale = (await getLocale()) as Locale;
    const returnTo = validateReturnTo((await headers()).get(RETURN_TO_HEADER)) ?? `/${area}`;
    redirect(loginUrl(locale, returnTo, { resume: false }));
  }
  // An unknown role is a contract mismatch, not a navigation case: the error boundary shows it.
  if (!isRole(user.role)) throw new Error("The API returned an unsupported role.");
  if (!canAccessPanel(user.role, area)) redirect(homePathFor(user.role));
  return user;
}

/**
 * `requirePanel(area)`, plus one permission from the same per-request `GET /me` (no extra request).
 * Without it the route renders the normal localized 404 page (S2.2 decision D3: the page is not
 * revealed, and nothing of it is rendered or fetched). Under the streamed panel layouts the HTTP
 * status can be 200; the page is `noindex` either way (decision P1). The API still authorizes every
 * request the page makes.
 */
export async function requirePermission(area: PanelArea, permission: string): Promise<CurrentUser> {
  const user = await requirePanel(area);
  if (!hasPermission(user, permission)) notFound();
  return user;
}
