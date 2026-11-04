import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { setRequestLocale } from "next-intl/server";

import { isLocale, LOCALES, type Locale } from "@/i18n/locales";

type LocaleParams = Promise<{ locale: string }>;

/**
 * Call at the top of every page and layout under app/[locale]: validates the locale segment and
 * enables static rendering for next-intl (setRequestLocale), as Cache Components requires.
 */
export async function enableStaticLocale(params: LocaleParams): Promise<Locale> {
  const { locale } = await params;
  if (!isLocale(locale)) notFound();
  setRequestLocale(locale);
  return locale;
}

/**
 * SEO alternates for a public/auth page available in every language (`path` without the locale,
 * e.g. "/" or "/login"):
 * - canonical: the page itself in the current language (one canonical per language, no conflicts);
 * - hreflang bn/en: the language versions;
 * - hreflang x-default: the language-neutral URL ("/" for the home page), which the proxy redirects to
 *   the visitor's language.
 * Relative URLs are made absolute with `metadataBase` (NEXT_PUBLIC_SITE_URL).
 */
export function localeAlternates(locale: Locale, path: string): Metadata["alternates"] {
  const suffix = path === "/" ? "" : path;
  return {
    canonical: `/${locale}${suffix}`,
    languages: {
      ...Object.fromEntries(LOCALES.map((language) => [language, `/${language}${suffix}`])),
      "x-default": path,
    },
  };
}
