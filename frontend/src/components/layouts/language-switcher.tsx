"use client";

import type { MouseEvent } from "react";
import { usePathname } from "next/navigation";
import { useLocale, useTranslations } from "next-intl";
import { cn } from "cn";

import { LOCALE_NATIVE_NAMES, LOCALES, type Locale } from "@/i18n/locales";
import { switchLocaleHref } from "@/i18n/paths";

/**
 * Switches between Bangla and English on the current page.
 *
 * - Plain links (full page load), so it works without JavaScript: the proxy stores the choice in the
 *   `lp_locale` cookie (public/auth pages: /bn/x ⇄ /en/x; panels: /{lang}/student → back to /student).
 * - With JavaScript, the current query string and #hash are carried over as well.
 * - Each language is written in its own script and marked with `lang`/`hreflang`.
 */
export function LanguageSwitcher({ className }: { className?: string }) {
  const t = useTranslations("common.languageSwitcher");
  const locale = useLocale() as Locale;
  // Server render: internal /{locale}/... path; browser: the visible URL. Both are normalized.
  const pathname = usePathname();

  function keepQueryAndHash(event: MouseEvent<HTMLAnchorElement>) {
    const link = event.currentTarget;
    link.href = `${link.pathname}${window.location.search}${window.location.hash}`;
  }

  return (
    <nav aria-label={t("label")} className={cn("flex items-center", className)}>
      <ul className="flex items-center gap-0.5 rounded-lg border p-0.5 text-sm">
        {LOCALES.map((option) => (
          <li key={option}>
            {option === locale ? (
              <span
                lang={option}
                aria-current="true"
                title={t("current", { language: LOCALE_NATIVE_NAMES[option] })}
                className="block rounded-md bg-secondary px-2.5 py-1 font-medium text-secondary-foreground"
              >
                {LOCALE_NATIVE_NAMES[option]}
              </span>
            ) : (
              // A plain <a> (full page load) is intended: the proxy must set the language cookie.
              <a
                href={switchLocaleHref(pathname, option)}
                lang={option}
                hrefLang={option}
                title={t("switchTo", { language: LOCALE_NATIVE_NAMES[option] })}
                onClick={keepQueryAndHash}
                className="block rounded-md px-2.5 py-1 text-muted-foreground transition-colors hover:bg-muted hover:text-foreground focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none"
              >
                {LOCALE_NATIVE_NAMES[option]}
              </a>
            )}
          </li>
        ))}
      </ul>
    </nav>
  );
}
