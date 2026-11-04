/**
 * Interface languages that have message catalogs (Master Instruction Part 21). Which one is the
 * platform default is NOT decided here: it is a platform setting read from the API
 * (`GET /api/v1/localization`), with the server-only `LOCALE_FALLBACK` when the API is unreachable.
 */
export const LOCALES = ["bn", "en"] as const;

export type Locale = (typeof LOCALES)[number];

/** Remembers the visitor's language. Set only by the proxy (HttpOnly); never read by client JS. */
export const LOCALE_COOKIE = "lp_locale";

export const LOCALE_COOKIE_MAX_AGE = 60 * 60 * 24 * 365;

export function isLocale(value: unknown): value is Locale {
  return typeof value === "string" && (LOCALES as readonly string[]).includes(value);
}

/** Open Graph locale per language (`og:locale`). */
export const OG_LOCALES: Record<Locale, string> = { bn: "bn_BD", en: "en_US" };

/** Each language's name in its own script, for the language switcher. */
export const LOCALE_NATIVE_NAMES: Record<Locale, string> = { bn: "বাংলা", en: "English" };
