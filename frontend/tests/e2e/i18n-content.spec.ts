import { expect, test, type BrowserContext, type Page } from "@playwright/test";

import bnAuth from "../../messages/bn/auth.json";
import bnCommon from "../../messages/bn/common.json";
import bnDev from "../../messages/bn/dev.json";
import bnNavigation from "../../messages/bn/navigation.json";
import bnPublic from "../../messages/bn/public.json";
import enAuth from "../../messages/en/auth.json";
import enCommon from "../../messages/en/common.json";
import enDev from "../../messages/en/dev.json";
import enNavigation from "../../messages/en/navigation.json";

/**
 * Translated page content (F4.4). Expected texts are read from the message catalogs, so the tests
 * follow wording changes. For every page in both languages they check that no text of the other
 * language is left: visible and screen-reader text, aria-label/title/alt/placeholder attributes,
 * the document title, the meta description and og:description, and open mobile drawers.
 */

type Locale = "bn" | "en";

const catalogs = {
  bn: { auth: bnAuth, common: bnCommon, dev: bnDev, navigation: bnNavigation },
  en: { auth: enAuth, common: enCommon, dev: enDev, navigation: enNavigation },
};

/** Brand names: not translated, shown on every page (logo, title, footer). */
const SITE_NAME = "Educational Learning Platform";
const BRAND_NAMES = [SITE_NAME, "Learning Platform"];

/**
 * Latin-script terms allowed on a Bangla page, per page, in addition to the brand names. Anything
 * marked translate="no" or with a non-Bangla lang is skipped as well. Never ordinary words.
 */
const ALLOWED_LATIN_ON_BANGLA_PAGE: Record<string, string[]> = {
  "/bn": ["MCQ"], // question type named in the features section
  // Developer page: technical names stay in English (F4.4 decision D5).
  "/dev/health": ["API", "CORS", "UTC", "Next.js", "ms"],
};

/** Every page, with the start of its document title in the given language. */
function pagesFor(locale: Locale) {
  const { auth, dev, navigation } = catalogs[locale];
  return [
    { path: `/${locale}`, title: SITE_NAME, exactTitle: true },
    { path: `/${locale}/login`, title: auth.login.metaTitle },
    { path: `/${locale}/register`, title: auth.register.metaTitle },
    { path: `/${locale}/forgot-password`, title: auth.forgotPassword.metaTitle },
    { path: `/${locale}/reset-password`, title: auth.resetPassword.metaTitle },
    // A layout's title.template does not apply to the page in its own segment (Next.js rule).
    { path: "/student", title: navigation.panels.dashboard, drawer: true },
    { path: "/admin", title: navigation.panels.dashboard, drawer: true },
    { path: "/marketing", title: navigation.panels.dashboard, drawer: true },
    // The dev layout's plain-string title replaces the root title template (pre-existing).
    { path: "/dev/health", title: dev.health.metaTitle, exactTitle: true },
    // Known F4.3 gap: not-found.tsx metadata is not applied, so the 404 title is the site name.
    // The page text itself is translated (heading checked in i18n.spec.ts).
    { path: `/${locale}/no-such-page`, title: SITE_NAME, exactTitle: true },
  ];
}

/** The site description with the class range, as the root layout renders it. */
function siteDescription(locale: Locale) {
  const [from, to] = locale === "bn" ? ["5ম", "12শ"] : ["5", "12"];
  return catalogs[locale].common.site.description.replace("{from}", from).replace("{to}", to);
}

async function useLocale(context: BrowserContext, baseURL: string | undefined, locale: Locale) {
  await context.addCookies([
    { name: "lp_locale", value: locale, url: baseURL ?? "http://localhost" },
  ]);
}

/** Every text, user-facing attribute and metadata text, minus parts marked as another language. */
async function collectPageTexts(page: Page, locale: Locale): Promise<string[]> {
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

const escapeRegExp = (text: string) => text.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");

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

function leftoversFor(locale: Locale, path: string, texts: string[]) {
  return locale === "bn"
    ? englishLeftIn(texts, [...BRAND_NAMES, ...(ALLOWED_LATIN_ON_BANGLA_PAGE[path] ?? [])])
    : banglaLeftIn(texts);
}

const isMobile = (page: Page) => (page.viewportSize()?.width ?? 1280) < 768;

test.describe("Bangla pages", () => {
  test("home page shows Bangla content and class labels", async ({ page }) => {
    await page.goto("/bn");
    await expect(page.getByRole("heading", { level: 1 })).toHaveText(bnPublic.hero.title);
    await expect(page.getByRole("heading", { level: 2, name: bnPublic.cta.title })).toBeVisible();
    for (const label of ["5ম শ্রেণি", "6ষ্ঠ শ্রেণি", "10ম শ্রেণি", "12শ শ্রেণি"]) {
      await expect(page.getByText(label, { exact: true })).toBeVisible();
    }
  });

  test("auth pages show Bangla headings", async ({ page }) => {
    for (const [path, texts] of [
      ["/bn/login", bnAuth.login],
      ["/bn/register", bnAuth.register],
      ["/bn/forgot-password", bnAuth.forgotPassword],
      ["/bn/reset-password", bnAuth.resetPassword],
    ] as const) {
      await page.goto(path);
      await expect(page.getByRole("heading", { level: 1 }), path).toHaveText(texts.title);
      await expect(page.getByText(bnAuth.shared.unavailableTitle)).toBeVisible();
    }
  });

  test("panels show Bangla dashboards", async ({ page, context, baseURL }) => {
    await useLocale(context, baseURL, "bn");
    for (const path of ["/student", "/admin", "/marketing"]) {
      await page.goto(path);
      await expect(page.getByRole("heading", { level: 1 }), path).toHaveText(
        bnNavigation.panels.dashboard,
      );
    }
  });

  test("Bangla pages fit a 390px screen without horizontal scrolling", async ({
    page,
    context,
    baseURL,
  }) => {
    await useLocale(context, baseURL, "bn");
    await page.setViewportSize({ width: 390, height: 844 });
    for (const { path } of pagesFor("bn").slice(0, -1)) {
      await page.goto(path);
      const overflow = await page.evaluate(
        () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
      );
      expect(overflow, path).toBeLessThanOrEqual(0);
    }
  });
});

test.describe("English pages", () => {
  test("home page shows English class labels", async ({ page }) => {
    await page.goto("/en");
    await expect(page.getByText("Class 5", { exact: true })).toBeVisible();
    await expect(page.getByText("Class 12", { exact: true })).toBeVisible();
  });
});

for (const locale of ["bn", "en"] as const) {
  const other = locale === "bn" ? "English" : "Bangla";

  test.describe(`${locale} pages: metadata and leftovers`, () => {
    test(`titles, description and og:description are in ${locale}`, async ({
      page,
      context,
      baseURL,
    }) => {
      await useLocale(context, baseURL, locale);
      const description = siteDescription(locale);
      for (const { path, title, exactTitle } of pagesFor(locale)) {
        await page.goto(path);
        await expect(page, path).toHaveTitle(
          exactTitle ? title : new RegExp(`^${escapeRegExp(title)} \\| `),
        );
        expect(
          await page.locator('meta[name="description"]').getAttribute("content"),
          `${path} description`,
        ).toBe(description);
        expect(
          await page.locator('meta[property="og:description"]').getAttribute("content"),
          `${path} og:description`,
        ).toBe(description);
      }
    });

    test(`no ${other} text is left on ${locale} pages`, async ({ page, context, baseURL }) => {
      await useLocale(context, baseURL, locale);
      for (const { path, drawer } of pagesFor(locale)) {
        await page.goto(path);
        await page.waitForLoadState("networkidle");
        expect(leftoversFor(locale, path, await collectPageTexts(page, locale)), path).toEqual([]);

        // Mobile drawers (home page, panels) render their content, including the close button
        // label, only when open.
        if (isMobile(page) && (path === `/${locale}` || drawer)) {
          const { navigation } = catalogs[locale];
          const open = drawer ? navigation.panels.openNavigation : navigation.public.openMenu;
          await page.getByRole("button", { name: open }).click();
          await expect(page.getByRole("dialog")).toBeVisible();
          expect(
            leftoversFor(locale, path, await collectPageTexts(page, locale)),
            `${path} (menu)`,
          ).toEqual([]);
        }
      }
    });
  });
}
