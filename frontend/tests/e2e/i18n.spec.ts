import { expect, test, type Page } from "@playwright/test";

import { formatDate, formatNumber } from "../../src/lib/format";

/**
 * Bilingual infrastructure (F4.3): language rendering, SEO tags, the language switcher (with and
 * without JavaScript), cookie persistence, Western digits and hydration. Translated page content is
 * covered by i18n-content.spec.ts.
 */
const BENGALI_DIGITS = /[০-৯]/;

function trackBrowserErrors(page: Page): string[] {
  const errors: string[] = [];
  page.on("console", (message) => {
    // 404 pages report their own status as a failed resource load; that is expected.
    if (message.type() === "error" && !message.text().startsWith("Failed to load resource")) {
      errors.push(message.text());
    }
  });
  page.on("pageerror", (error) => errors.push(error.message));
  return errors;
}

test.describe("both languages", () => {
  for (const locale of ["bn", "en"] as const) {
    test(`/${locale} pages render with lang="${locale}" and no console or hydration errors`, async ({
      page,
      context,
      baseURL,
    }) => {
      await context.addCookies([{ name: "lp_locale", value: locale, url: baseURL! }]);
      const errors = trackBrowserErrors(page);
      const paths = ["", "/login", "/register", "/forgot-password", "/reset-password"]
        .map((path) => `/${locale}${path}`)
        .concat(["/student", "/admin", "/marketing", `/${locale}/no-such-page`]);

      for (const path of paths) {
        await page.goto(path);
        await page.waitForLoadState("networkidle");
        await expect(page.locator("html"), path).toHaveAttribute("lang", locale);
        const text = await page.locator("body").innerText();
        expect(text, `Bengali digits on ${path}`).not.toMatch(BENGALI_DIGITS);
      }
      expect(errors).toEqual([]);
    });
  }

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
    await page.goto("/student");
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

  test("panel: switches language but keeps the unprefixed URL", async ({ page }) => {
    await page.goto("/student");
    await expect(page.locator("html")).toHaveAttribute("lang", "bn");

    await page
      .getByRole("navigation", { name: "ভাষা" })
      .getByRole("link", { name: "English" })
      .click();

    await expect(page).toHaveURL(/\/student$/);
    await expect(page.locator("html")).toHaveAttribute("lang", "en");

    // The choice applies to every panel and to public pages.
    await page.goto("/admin");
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
