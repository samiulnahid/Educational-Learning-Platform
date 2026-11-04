import { isLocale, type Locale } from "@/i18n/locales";

/**
 * URL rules, shared by the proxy, the language-aware Link and the language switcher.
 *
 * - Public and auth pages carry the language: /bn/..., /en/...
 * - Panel pages (and dev pages) never do: /student, /admin, /marketing, /dev. The proxy rewrites them
 *   internally to /{locale}/..., so their public URL is always unprefixed.
 */
export const PANEL_ROOTS = ["student", "admin", "marketing", "dev"] as const;

type SplitHref = { pathname: string; suffix: string };

/** Splits "/a/b?x=1#h" into the pathname and the "?query#hash" suffix. */
function splitHref(href: string): SplitHref {
  const index = href.search(/[?#]/);
  return index === -1
    ? { pathname: href, suffix: "" }
    : { pathname: href.slice(0, index), suffix: href.slice(index) };
}

/** Removes a leading /bn or /en segment: "/bn/login" → "/login", "/en" → "/". */
export function stripLocale(pathname: string): string {
  const segments = pathname.split("/");
  return isLocale(segments[1]) ? `/${segments.slice(2).join("/")}` : pathname;
}

/** The locale prefix of a pathname, if any. */
export function localeOf(pathname: string): Locale | undefined {
  const first = pathname.split("/")[1];
  return isLocale(first) ? first : undefined;
}

/** Whether a (locale-free or prefixed) pathname belongs to a panel or dev area. */
export function isPanelPath(pathname: string): boolean {
  const first = stripLocale(pathname).split("/")[1] ?? "";
  return (PANEL_ROOTS as readonly string[]).includes(first);
}

/**
 * The href to render for an internal link in the given language.
 * - External URLs, protocol-relative URLs and pure "#hash"/"?query" links are returned unchanged.
 * - Panel paths are returned WITHOUT a language prefix (an existing prefix is removed).
 * - Public/auth paths get the language prefix (an existing prefix is replaced).
 */
export function localizeHref(href: string, locale: Locale): string {
  if (!href.startsWith("/") || href.startsWith("//")) return href;

  const { pathname, suffix } = splitHref(href);
  const bare = stripLocale(pathname);
  if (isPanelPath(bare)) return `${bare}${suffix}`;

  return `/${locale}${bare === "/" ? "" : bare}${suffix}`;
}

/**
 * Where the language switcher points, for the page currently shown at `pathname`
 * (the browser URL, or the internal /{locale}/... path during server rendering).
 * - Public/auth: the same page in the target language.
 * - Panels: /{target}/student... — the proxy answers with a redirect back to the unprefixed URL and
 *   stores the language in the cookie, so a panel never keeps a prefixed URL.
 */
export function switchLocaleHref(pathname: string, target: Locale, suffix = ""): string {
  const bare = stripLocale(pathname);
  return `/${target}${bare === "/" ? "" : bare}${suffix}`;
}
