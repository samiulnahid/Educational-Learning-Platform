import type { Locale } from "@/i18n/locales";
import {
  canAccessPanel,
  homePathFor,
  isPanelArea,
  type PanelArea,
  type Role,
} from "@/lib/auth/roles";

/**
 * Where the login page may send a user afterwards (S1.7b). A return path comes from the URL, so it is
 * untrusted: only same-origin panel paths are accepted, anything else falls back to the role's home.
 * This prevents open redirects; it grants nothing (the API authorizes every request).
 */

/** Query parameter of the login page: the panel path to return to. */
export const RETURN_TO_PARAM = "returnTo";

/** Query parameter of the login page: `resume=0` disables the silent refresh (the session ended). */
export const RESUME_PARAM = "resume";

/**
 * One-time marker the login page adds to the target after a silent resume. If the proxy then still
 * finds no access cookie, it sends the user to the login form with `resume=0` instead of resuming
 * again, so a session that cannot reach the Next.js server can never loop.
 */
export const RESUMED_MARKER = "lp_resumed";

/** Request header the proxy sets on panel requests: the visible path, for the server-side guard. */
export const RETURN_TO_HEADER = "x-lp-return-to";

const MAX_RETURN_TO_LENGTH = 2048;
const BASE = "http://return-to.invalid";

/**
 * The validated, normalized return path (`/student?tab=1`), or `undefined`.
 * Accepted: a path starting with a single "/", naming a panel (`/student`, `/admin`, `/marketing`,
 * or below them), without backslashes, control characters, a scheme or another origin, at most
 * 2,048 characters. The hash is dropped, as is the resume marker.
 */
export function validateReturnTo(value: string | null | undefined): string | undefined {
  if (typeof value !== "string" || value.length === 0 || value.length > MAX_RETURN_TO_LENGTH) {
    return undefined;
  }
  // "//host" and "/\host" are protocol-relative in browsers; backslashes are never needed.
  if (!value.startsWith("/") || value.startsWith("//") || value.includes("\\")) return undefined;
  if (/[\u0000-\u001f\u007f]/.test(value)) return undefined; // control characters

  let url: URL;
  try {
    url = new URL(value, BASE);
  } catch {
    return undefined;
  }
  if (url.origin !== BASE) return undefined;

  // The URL parser resolves "." and ".." segments, so the area is checked on the final path.
  const area = url.pathname.split("/")[1];
  if (!isPanelArea(area)) return undefined;

  url.searchParams.delete(RESUMED_MARKER);
  return `${url.pathname}${url.search}`;
}

/** The panel a validated return path belongs to. */
export function areaOf(returnTo: string): PanelArea | undefined {
  const area = returnTo.split(/[/?#]/)[1];
  return isPanelArea(area) ? area : undefined;
}

/**
 * Where a signed-in user goes: the return path when it is valid and in a panel the role may open,
 * otherwise the role's own panel home (a Student never lands on /admin, even if asked to).
 */
export function landingPathFor(role: Role, returnTo: string | null | undefined): string {
  const path = validateReturnTo(returnTo);
  const area = path ? areaOf(path) : undefined;
  return path && area && canAccessPanel(role, area) ? path : homePathFor(role);
}

/**
 * The URL to load after sign-in: the landing path in the user's language. A prefixed panel URL
 * (`/en/student`) makes the proxy store the language and redirect to the unprefixed panel URL.
 */
export function signedInUrl(
  landingPath: string,
  language: Locale,
  { resumed = false }: { resumed?: boolean } = {},
): string {
  const url = new URL(`/${language}${landingPath}`, BASE);
  if (resumed) url.searchParams.set(RESUMED_MARKER, "1");
  return `${url.pathname}${url.search}`;
}

/** The localized login page, with an optional (validated) return path. */
export function loginUrl(
  locale: Locale,
  returnTo?: string,
  { resume = true }: { resume?: boolean } = {},
): string {
  const params = new URLSearchParams();
  const path = validateReturnTo(returnTo);
  if (path) params.set(RETURN_TO_PARAM, path);
  if (!resume) params.set(RESUME_PARAM, "0");
  const query = params.toString();
  return `/${locale}/login${query ? `?${query}` : ""}`;
}
