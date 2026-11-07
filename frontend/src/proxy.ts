import { type NextRequest, NextResponse } from "next/server";

import { getLocaleFallback, getServerEnv } from "@/config/env.server";
import { isLocale, LOCALE_COOKIE, LOCALE_COOKIE_MAX_AGE, type Locale } from "@/i18n/locales";
import { isPanelPath, localeOf, stripLocale } from "@/i18n/paths";
import { createApiClient } from "@/lib/api/client";
import { ACCESS_TOKEN_COOKIE } from "@/lib/auth/constants";
import { loginUrl, RESUMED_MARKER, RETURN_TO_HEADER, validateReturnTo } from "@/lib/auth/return-to";
import { isPanelArea } from "@/lib/auth/roles";
import { getLocalizationSettings } from "@/services/localization";

/**
 * Language routing (F4) and the coarse session redirect of the role panels (S1.7b). This is NOT an
 * authentication or authorization mechanism: it only chooses the language, the internal route and
 * whether to show the login page first. Access control is enforced by the API.
 *
 * - Public/auth URLs carry the language (/bn/..., /en/...). Without one → 307 to the prefixed URL,
 *   language from: cookie → Accept-Language → platform default.
 * - Panel URLs (/student, /admin, /marketing, /dev) stay unprefixed and are rewritten internally to
 *   /{locale}/..., language from: cookie → platform default.
 * - A prefixed panel URL (/bn/student) → 307 to the unprefixed URL, remembering the language.
 * - Every prefixed public page remembers its language in the `lp_locale` cookie (page loads only:
 *   background router fetches never change it, see `isBackgroundFetch`).
 */
export async function proxy(request: NextRequest) {
  const { pathname, search } = request.nextUrl;
  const prefix = localeOf(pathname);

  // S1.7b: coarse session redirect for the role panels, before any rewrite or redirect.
  const sessionRedirect = await panelSessionRedirect(request, prefix);
  if (sessionRedirect) return sessionRedirect;

  if (prefix) {
    if (isPanelPath(pathname)) {
      return withLocaleCookie(
        NextResponse.redirect(
          new URL(`${stripLocale(pathname)}${withoutResumedMarker(search)}`, request.url),
          307,
        ),
        request,
        prefix,
      );
    }
    return withLocaleCookie(NextResponse.next(), request, prefix);
  }

  if (isPanelPath(pathname)) {
    // The marker has done its job once the access cookie is present: keep panel URLs clean.
    if (search !== withoutResumedMarker(search)) {
      return NextResponse.redirect(
        new URL(`${pathname}${withoutResumedMarker(search)}`, request.url),
        307,
      );
    }
    const locale = await resolveLocale(request, false);
    // The visible path, for the server-side guard's return path. Always overwritten, never trusted
    // from the client (the login page validates it again).
    const headers = new Headers(request.headers);
    headers.set(RETURN_TO_HEADER, `${pathname}${search}`);
    return NextResponse.rewrite(new URL(`/${locale}${pathname}${search}`, request.url), {
      request: { headers },
    });
  }

  const locale = await resolveLocale(request, true);
  const target = `/${locale}${pathname === "/" ? "" : pathname}${search}`;
  return NextResponse.redirect(new URL(target, request.url), 307);
}

export const config = {
  // Everything except Next.js internals, API routes and files with an extension (icons, images…).
  matcher: ["/((?!_next|api|.*\\..*).*)"],
};

/**
 * S1.7b (security-zone S1-G): a role-panel request (`/student`, `/admin`, `/marketing`, with or
 * without a language prefix) without the `lp_at` cookie goes to the localized login page, with the
 * panel path as `returnTo`. The login page first tries a silent refresh (`lp_at` lasts 15 minutes,
 * the session 14 days, and `lp_rt` never reaches this server).
 *
 * A HINT ONLY: the cookie's presence proves nothing. The panel layout checks the session with
 * `GET /api/v1/me`, and the API authorizes every request. `/dev` is not a role panel.
 *
 * After a silent resume the login page marks the target (`lp_resumed=1`); arriving here without the
 * cookie anyway means the cookie cannot reach this server, so the login form is shown (`resume=0`)
 * instead of resuming again: no redirect loop.
 */
async function panelSessionRedirect(request: NextRequest, prefix: Locale | undefined) {
  const { pathname, search } = request.nextUrl;
  const area = stripLocale(pathname).split("/")[1];
  if (!isPanelArea(area) || request.cookies.get(ACCESS_TOKEN_COOKIE)?.value) return undefined;

  const resumed = new URLSearchParams(search).has(RESUMED_MARKER);
  const panelPath = stripLocale(pathname);
  // An over-long query string is dropped rather than losing the panel path.
  const returnTo =
    validateReturnTo(`${panelPath}${withoutResumedMarker(search)}`) ?? validateReturnTo(panelPath);
  const locale = prefix ?? (await resolveLocale(request, false));
  const response = NextResponse.redirect(
    new URL(loginUrl(locale, returnTo, { resume: !resumed }), request.url),
    307,
  );
  // A prefixed panel URL also remembers its language, as without the redirect.
  return prefix ? withLocaleCookie(response, request, prefix) : response;
}

/** The query string without the one-time resume marker ("" when nothing else is left). */
function withoutResumedMarker(search: string): string {
  if (!search) return search;
  const params = new URLSearchParams(search);
  if (!params.has(RESUMED_MARKER)) return search;
  params.delete(RESUMED_MARKER);
  const rest = params.toString();
  return rest ? `?${rest}` : "";
}

/**
 * Sets `lp_locale` when it differs from the language being shown. HttpOnly: never read by client JS.
 * Not for background fetches (router prefetches and RSC requests): a prefetch started before a
 * language switch could finish after it and revert the user's choice.
 */
function withLocaleCookie(response: NextResponse, request: NextRequest, locale: Locale) {
  if (!isBackgroundFetch(request) && request.cookies.get(LOCALE_COOKIE)?.value !== locale) {
    response.cookies.set(LOCALE_COOKIE, locale, {
      httpOnly: true,
      sameSite: "lax",
      path: "/",
      maxAge: LOCALE_COOKIE_MAX_AGE,
      secure: process.env.NODE_ENV !== "development",
    });
  }
  return response;
}

/**
 * Next.js removes its router headers (`rsc`, `next-router-prefetch`, …) before the proxy runs, so
 * standard browser signals are used instead:
 * - Fetch Metadata: page loads are `navigate`, router fetches `cors`.
 * - Without it (older browsers, e.g. Safari before 16.4): page loads accept `text/html`, router
 *   fetches send the `fetch()` default `*\/*`.
 */
function isBackgroundFetch(request: NextRequest) {
  const mode = request.headers.get("sec-fetch-mode");
  if (mode !== null) return mode !== "navigate";
  return !acceptsHtml(request.headers.get("accept"));
}

/**
 * Whether an Accept header lists `text/html` with q > 0 (case-insensitive). Defensive like
 * `preferredLocale`: truncated, at most 50 entries, invalid q-values do not count.
 */
function acceptsHtml(header: string | null): boolean {
  if (!header) return false;

  return header
    .slice(0, 1024)
    .split(",", 50)
    .some((part) => {
      const [type = "", ...params] = part.trim().toLowerCase().split(";");
      if (type.trim() !== "text/html") return false;
      const qParam = params.map((p) => p.trim()).find((p) => p.startsWith("q="));
      const q = qParam === undefined ? 1 : Number(qParam.slice(2));
      return Number.isFinite(q) && q > 0 && q <= 1;
    });
}

async function resolveLocale(request: NextRequest, useAcceptLanguage: boolean): Promise<Locale> {
  const cookie = request.cookies.get(LOCALE_COOKIE)?.value;
  if (isLocale(cookie)) return cookie;

  if (useAcceptLanguage) {
    const preferred = preferredLocale(request.headers.get("accept-language"));
    if (preferred) return preferred;
  }

  return platformDefaultLocale();
}

/**
 * Best supported language from an Accept-Language header ("bn-BD" matches "bn"). Defensive: the
 * header is truncated and at most 20 entries are considered; invalid q-values are ignored.
 */
function preferredLocale(header: string | null): Locale | undefined {
  if (!header) return undefined;

  return header
    .slice(0, 512)
    .split(",", 20)
    .map((part, index) => {
      const [tag = "", ...params] = part.trim().split(";");
      const qParam = params.map((p) => p.trim()).find((p) => p.startsWith("q="));
      const q = qParam === undefined ? 1 : Number(qParam.slice(2));
      return { base: tag.toLowerCase().split("-")[0], q, index };
    })
    .filter((entry) => Number.isFinite(entry.q) && entry.q > 0 && entry.q <= 1)
    .sort((a, b) => b.q - a.q || a.index - b.index)
    .map((entry) => entry.base)
    .find(isLocale);
}

const PLATFORM_DEFAULT_TTL_MS = 60_000;
const PLATFORM_DEFAULT_TIMEOUT_MS = 1_500;

let platformDefault: { value: Locale; expiresAt: number } | undefined;

/**
 * The platform default language from the API, cached per server process. When the API is down,
 * slow or returns something unexpected, the validated `LOCALE_FALLBACK` is used (cached briefly).
 */
async function platformDefaultLocale(): Promise<Locale> {
  if (platformDefault && platformDefault.expiresAt > Date.now()) return platformDefault.value;

  let value: Locale | undefined;
  try {
    const client = createApiClient({ baseUrl: () => getServerEnv().apiBaseUrl });
    const settings = await getLocalizationSettings(client, {
      signal: AbortSignal.timeout(PLATFORM_DEFAULT_TIMEOUT_MS),
      cache: "no-store",
    });
    if (isLocale(settings.defaultLanguage)) value = settings.defaultLanguage;
  } catch {
    // API unreachable or misconfigured: use the configured fallback below.
  }

  const resolved = value ?? getLocaleFallback();
  platformDefault = {
    value: resolved,
    // Retry the API sooner when it was unavailable.
    expiresAt: Date.now() + (value ? PLATFORM_DEFAULT_TTL_MS : PLATFORM_DEFAULT_TTL_MS / 6),
  };
  return resolved;
}
