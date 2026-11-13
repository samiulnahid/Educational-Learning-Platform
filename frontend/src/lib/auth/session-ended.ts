import { isLocale } from "@/i18n/locales";
import { ApiError, isApiError } from "@/lib/api/errors";
import { AUTH_ERROR_CODES } from "@/lib/auth/constants";
import { areaOf, loginUrl } from "@/lib/auth/return-to";

/**
 * A browser request that still fails with `401` has already had its one refresh (API client), so the
 * session has ended. A failed sign-in (`auth.invalid_credentials`) is not a session ending.
 */
export function isSessionEnded(error: unknown): error is ApiError {
  return (
    isApiError(error) && error.status === 401 && error.code !== AUTH_ERROR_CODES.invalidCredentials
  );
}

let leaving = false;

/**
 * Whether the page is already leaving for the login page because the session ended. Unsaved-changes
 * prompts (`beforeunload`) stay silent then: nothing could be saved anymore (S2.2c).
 */
export function isLeavingEndedSession(): boolean {
  return leaving;
}

/**
 * In a panel: one full navigation to the localized login page, returning here afterwards, with
 * `resume=0` (the refresh already failed, so the login page shows the form: no loop). Elsewhere it
 * does nothing. Never repeated while the page is unloading.
 */
export function leaveEndedSession(): void {
  if (leaving || typeof window === "undefined") return;
  const { pathname, search } = window.location;
  const locale = document.documentElement.lang;
  if (!areaOf(pathname) || !isLocale(locale)) return;
  leaving = true;
  window.location.assign(loginUrl(locale, `${pathname}${search}`, { resume: false }));
}
