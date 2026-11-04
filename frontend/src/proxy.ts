import { type NextRequest, NextResponse } from "next/server";

import { getLocaleFallback, getServerEnv } from "@/config/env.server";
import { isLocale, LOCALE_COOKIE, LOCALE_COOKIE_MAX_AGE, type Locale } from "@/i18n/locales";
import { isPanelPath, localeOf, stripLocale } from "@/i18n/paths";
import { createApiClient } from "@/lib/api/client";
import { getLocalizationSettings } from "@/services/localization";

/**
 * Language routing (F4). This is NOT an authentication or authorization mechanism: it only chooses
 * the language and the internal route. Access control is enforced by the API; the coarse session
 * redirect of S1 will be added at the marked place, before any rewrite.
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

  // (S1: coarse session redirect for panel areas goes here, before any rewrite or redirect.)

  if (prefix) {
    if (isPanelPath(pathname)) {
      return withLocaleCookie(
        NextResponse.redirect(new URL(`${stripLocale(pathname)}${search}`, request.url), 307),
        request,
        prefix,
      );
    }
    return withLocaleCookie(NextResponse.next(), request, prefix);
  }

  if (isPanelPath(pathname)) {
    const locale = await resolveLocale(request, false);
    return NextResponse.rewrite(new URL(`/${locale}${pathname}${search}`, request.url));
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
