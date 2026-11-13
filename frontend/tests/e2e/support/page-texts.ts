import type { Page } from "@playwright/test";

import type { Locale } from "./i18n";

/** Brand names: not translated, shown on every page (logo, title, footer). */
export const SITE_NAME = "Educational Learning Platform";
const BRAND_NAMES = [SITE_NAME, "Learning Platform"];

/**
 * Latin-script terms allowed on a Bangla page, per page, in addition to the brand names. Anything
 * marked translate="no" or with a non-Bangla lang is skipped as well. Never ordinary words.
 */
const ALLOWED_LATIN_ON_BANGLA_PAGE: Record<string, string[]> = {
  "/bn": ["MCQ"], // question type named in the features section
  // Developer page: technical names stay in English (F4.4 decision D5).
  "/dev/health": ["API", "CORS", "UTC", "Next.js", "ms"],
  // Audit log (S2.4): times and the date filters are in UTC, named as such in both languages.
  "/admin/audit-logs": ["UTC"],
};

/** Every text, user-facing attribute and metadata text, minus parts marked as another language. */
export async function collectPageTexts(page: Page, locale: Locale): Promise<string[]> {
  return page.evaluate((lang) => {
    const excluded = (element: Element | null) =>
      !!element?.closest(`[translate="no"], [lang]:not([lang="${lang}"]), script, style, noscript`);
    const texts: string[] = [document.title];
    for (const selector of ['meta[name="description"]', 'meta[property="og:description"]']) {
      const content = document.querySelector(selector)?.getAttribute("content");
      if (content) texts.push(content);
    }

    const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
    for (let node = walker.nextNode(); node; node = walker.nextNode()) {
      if (!excluded(node.parentElement) && node.textContent?.trim()) texts.push(node.textContent);
    }
    for (const element of document.body.querySelectorAll("*")) {
      if (excluded(element)) continue;
      for (const name of ["aria-label", "title", "alt", "placeholder"]) {
        const value = element.getAttribute(name);
        if (value?.trim()) texts.push(value);
      }
    }
    return texts;
  }, locale);
}

export const escapeRegExp = (text: string) => text.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");

/** Texts that still contain Latin letters once the allowed names are removed. */
function englishLeftIn(texts: string[], allowed: string[]): string[] {
  return texts
    .map((text) =>
      allowed.reduce(
        (rest, term) =>
          rest.replace(new RegExp(`(^|[^A-Za-z])${escapeRegExp(term)}(?![A-Za-z])`, "g"), "$1"),
        text,
      ),
    )
    .filter((rest) => /[A-Za-z]/.test(rest));
}

/** Texts that contain Bengali script. */
const banglaLeftIn = (texts: string[]) => texts.filter((text) => /[ঀ-৿]/.test(text));

/** Texts of the other language left on a page: English on Bangla pages, Bangla on English pages. */
export function leftoversFor(locale: Locale, path: string, texts: string[]) {
  return locale === "bn"
    ? englishLeftIn(texts, [...BRAND_NAMES, ...(ALLOWED_LATIN_ON_BANGLA_PAGE[path] ?? [])])
    : banglaLeftIn(texts);
}
