import { expect, test } from "@playwright/test";

import { formatDate, formatNumber } from "../../src/lib/format";
import { LOCALES, trackBrowserErrors, useLocale } from "./support/i18n";
import { getUser, openPage, requestsOf, signInAs } from "./support/stub";

/**
 * Bilingual infrastructure (F4.3): language rendering, SEO tags, the language switcher (with and
 * without JavaScript), cookie persistence, Western digits and hydration. Translated page content is
 * covered by i18n-content.spec.ts.
 */
const BENGALI_DIGITS = /[০-৯]/;

test.describe("both languages", () => {
  for (const locale of LOCALES) {
    test(`/${locale} pages render with lang="${locale}" and no console or hydration errors`, async ({
      page,
      context,
      baseURL,
    }) => {
      await useLocale(context, baseURL, locale);
      // 404 pages report their own status as a failed resource load; that is expected.
      const errors = trackBrowserErrors(page, { allowFailedResources: true });
      const paths = [
        "",
        "/login",
        "/register",
        "/forgot-password",
        "/reset-password",
        "/accept-invitation",
      ]
        .map((path) => `/${locale}${path}`)
        .concat(["/student", "/admin", "/marketing", `/${locale}/no-such-page`]);

      for (const path of paths) {
        await openPage(page, path, locale);
        await page.waitForLoadState("networkidle");
        await expect(page.locator("html"), path).toHaveAttribute("lang", locale);
        const text = await page.locator("body").innerText();
        expect(text, `Bengali digits on ${path}`).not.toMatch(BENGALI_DIGITS);
      }
      expect(errors).toEqual([]);
    });
  }

  test("Bangla text is rendered with the Bengali font", async ({ page }) => {
    await page.goto("/bn");
    await page.evaluate(() => document.fonts.ready);
    const heading = page.getByRole("heading", { level: 1 });
    // The Latin fonts have no Bengali glyphs; Noto Sans Bengali is the fallback in every stack.
    expect(await heading.evaluate((element) => getComputedStyle(element).fontFamily)).toMatch(
      /Noto Sans Bengali/,
    );
    const loaded = await page.evaluate(() =>
      [...document.fonts].some(
        (font) =>
          font.family.replace(/["']/g, "") === "Noto Sans Bengali" && font.status === "loaded",
      ),
    );
    expect(loaded, "a Noto Sans Bengali face was downloaded and used").toBe(true);
  });

  test("the 404 page is translated", async ({ page }) => {
    await page.goto("/bn/no-such-page");
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("পৃষ্ঠাটি পাওয়া যায়নি");
    await page.goto("/en/no-such-page");
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("Page not found");
  });
});

test.describe("SEO", () => {
  test("public pages have a self canonical, hreflang alternates and og:locale", async ({
    page,
  }) => {
    for (const [path, ogLocale, ogAlternate] of [
      ["/en/login", "en_US", "bn_BD"],
      ["/bn", "bn_BD", "en_US"],
    ] as const) {
      await page.goto(path);
      const href = (selector: string) => page.locator(selector).first().getAttribute("href");
      expect(await href('link[rel="canonical"]')).toMatch(new RegExp(`${path}$`));
      const bare = path.replace(/^\/(bn|en)/, "") || "/";
      expect(await href('link[rel="alternate"][hreflang="bn"]')).toMatch(
        new RegExp(`/bn${bare === "/" ? "" : bare}$`),
      );
      expect(await href('link[rel="alternate"][hreflang="en"]')).toMatch(
        new RegExp(`/en${bare === "/" ? "" : bare}$`),
      );
      // x-default: the language-neutral URL ("/" for the home page, emitted as the bare origin).
      expect(await href('link[rel="alternate"][hreflang="x-default"]')).toMatch(
        bare === "/" ? /^https?:\/\/[^/]+\/?$/ : new RegExp(`[^/]${bare}$`),
      );
      expect(await page.locator('meta[property="og:locale"]').getAttribute("content")).toBe(
        ogLocale,
      );
      expect(
        await page.locator('meta[property="og:locale:alternate"]').getAttribute("content"),
      ).toBe(ogAlternate);
    }
  });

  test("panels are noindex and carry no hreflang alternates", async ({ page }) => {
    await openPage(page, "/student", "bn");
    expect(await page.locator('meta[name="robots"]').getAttribute("content")).toContain("noindex");
    await expect(page.locator('link[rel="alternate"][hreflang]')).toHaveCount(0);
  });
});

test.describe("language switcher", () => {
  test("public page: switches language, keeps the page, query and hash, and remembers it", async ({
    page,
    context,
  }) => {
    await page.goto("/en/login?next=abc#form");
    const switcher = page.getByRole("navigation", { name: "Language" });
    await expect(switcher.locator('[aria-current="true"]')).toHaveText("English");

    await switcher.getByRole("link", { name: "বাংলা" }).click();

    await expect(page).toHaveURL(/\/bn\/login\?next=abc#form$/);
    await expect(page.locator("html")).toHaveAttribute("lang", "bn");
    await expect(page.getByRole("navigation", { name: "ভাষা" })).toBeVisible();
    const cookie = (await context.cookies()).find((c) => c.name === "lp_locale");
    expect(cookie).toMatchObject({ value: "bn", httpOnly: true, sameSite: "Lax", path: "/" });

    // Remembered: an unprefixed URL now opens in Bangla.
    await page.goto("/");
    await expect(page).toHaveURL(/\/bn$/);
  });

  test("public page: works without JavaScript", async ({ browser, baseURL }) => {
    const context = await browser.newContext({ javaScriptEnabled: false, baseURL });
    const page = await context.newPage();

    await page.goto("/bn/forgot-password");
    await page
      .getByRole("navigation", { name: "ভাষা" })
      .getByRole("link", { name: "English" })
      .click();

    await expect(page).toHaveURL(/\/en\/forgot-password$/);
    await expect(page.locator("html")).toHaveAttribute("lang", "en");
    await context.close();
  });

  test("panel: switches language, keeps the unprefixed URL and saves the preference", async ({
    page,
    context,
  }) => {
    const { user } = await signInAs(context, "Student", { language: "bn" });
    await page.goto("/student?tab=2#top");
    await expect(page.locator("html")).toHaveAttribute("lang", "bn");

    await page
      .getByRole("navigation", { name: "ভাষা" })
      .getByRole("link", { name: "English" })
      .click();

    await expect(page).toHaveURL(/\/student\?tab=2#top$/);
    await expect(page.locator("html")).toHaveAttribute("lang", "en");
    // Saved for the user (PUT /api/v1/me/language, with the CSRF token) before the page changed.
    expect((await getUser(user.id)).preferredLanguage).toBe("en");
    const saves = (await requestsOf(user.id)).filter((r) => r.path === "/api/v1/me/language");
    expect(saves).toEqual([
      expect.objectContaining({ method: "PUT", source: "browser", csrf: true }),
    ]);

    // The choice applies to the panel on the next visit and to public pages.
    await page.goto("/student");
    await expect(page.locator("html")).toHaveAttribute("lang", "en");
    await page.goto("/");
    await expect(page).toHaveURL(/\/en$/);
  });
});

test.describe("number and date formatting", () => {
  test("helpers always produce Western digits, also for Bangla", () => {
    expect(formatNumber(1234567.5, "bn")).toBe("12,34,567.5");
    expect(formatNumber(1234567.5, "en")).toBe("1,234,567.5");
    expect(formatNumber(0.42, "bn", "percent")).not.toMatch(BENGALI_DIGITS);
    const date = new Date(Date.UTC(2026, 10, 4, 12));
    expect(formatDate(date, "bn", "long")).not.toMatch(BENGALI_DIGITS);
    expect(formatDate(date, "bn", "long")).toMatch(/2026/);
    expect(formatDate(date, "en", "long")).toMatch(/2026/);
  });
});
