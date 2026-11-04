import { expect, test, type BrowserContext, type Page } from "@playwright/test";

/**
 * Smoke tests for the existing pages. Assertions on English text use /en/... URLs (public/auth) or
 * the `lp_locale=en` cookie (panels), so they do not depend on the platform default language.
 * Bilingual behaviour (switcher, both languages, SEO, digits) is covered by i18n.spec.ts.
 */

/** Fails the test if the page logs a console error or throws an uncaught exception. */
function trackBrowserErrors(page: Page): string[] {
  const errors: string[] = [];
  page.on("console", (message) => {
    if (message.type() === "error") errors.push(message.text());
  });
  page.on("pageerror", (error) => errors.push(error.message));
  return errors;
}

const isMobile = (page: Page) => (page.viewportSize()?.width ?? 1280) < 768;

/** Panel/dev URLs: /student, /admin/x, /marketing?y (never with a language prefix). */
const PANEL_PATH = /^\/(student|admin|marketing|dev)(\/|$|\?)/;
const PREFIXED_PANEL_PATH = /^\/(bn|en)\/(student|admin|marketing|dev)(\/|$|\?)/;

/** Panels have unprefixed URLs; their language comes from the cookie the proxy reads. */
async function useEnglishPanels(context: BrowserContext, baseURL: string | undefined) {
  await context.addCookies([
    { name: "lp_locale", value: "en", url: baseURL ?? "http://localhost" },
  ]);
}

test.describe("public website", () => {
  test("homepage renders hero, sections and footer", async ({ page }) => {
    const errors = trackBrowserErrors(page);
    await page.goto("/en");

    await expect(page.getByRole("heading", { level: 1 })).toHaveText(
      "Learn with clarity, one topic at a time",
    );
    for (const heading of [
      "A complete learning companion for school",
      "Built around how students learn best",
      "Everything needed to learn, practise and revise",
      "Ready to start learning?",
    ]) {
      await expect(page.getByRole("heading", { level: 2, name: heading })).toBeVisible();
    }
    await expect(page.getByRole("contentinfo")).toBeVisible();
    expect(errors).toEqual([]);
  });

  test("header navigation works on every screen size", async ({ page }) => {
    await page.goto("/en");

    if (isMobile(page)) {
      await page.getByRole("button", { name: "Open menu" }).click();
      const drawer = page.getByRole("dialog");
      await expect(drawer).toBeVisible();
      await drawer.getByRole("link", { name: "Features" }).click();
      await expect(drawer).toBeHidden();
    } else {
      await page
        .getByRole("navigation", { name: "Main" })
        .getByRole("link", { name: "Features" })
        .click();
    }
    await expect(page).toHaveURL(/\/en#features$/);
  });
});

test.describe("auth pages", () => {
  for (const [path, heading] of [
    ["/en/login", "Log in"],
    ["/en/register", "Create your account"],
    ["/en/forgot-password", "Forgot your password?"],
    ["/en/reset-password", "Set a new password"],
  ] as const) {
    test(`${path} renders a disabled form with a notice`, async ({ page }) => {
      const errors = trackBrowserErrors(page);
      await page.goto(path);

      await expect(page.getByRole("heading", { level: 1 })).toHaveText(heading);
      await expect(page.getByText("Accounts are not available yet")).toBeVisible();
      await expect(
        page.getByRole("button", {
          name: /log in|create account|send reset link|update password/i,
        }),
      ).toBeDisabled();
      expect(errors).toEqual([]);
    });
  }
});

test.describe("panels", () => {
  for (const [path, panel] of [
    ["/student", "Student"],
    ["/admin", "Admin"],
    ["/marketing", "Marketing"],
  ] as const) {
    test(`${panel} panel layout renders`, async ({ page, context, baseURL }) => {
      await useEnglishPanels(context, baseURL);
      const errors = trackBrowserErrors(page);
      await page.goto(path);

      await expect(page).toHaveURL(new RegExp(`${path}$`)); // stays unprefixed

      await expect(page.getByRole("heading", { level: 1 })).toHaveText("Dashboard");
      await expect(page.getByRole("navigation", { name: "breadcrumb" })).toContainText(panel);

      if (isMobile(page)) {
        await page.getByRole("button", { name: "Open navigation" }).click();
      }
      const nav = page.getByRole("navigation", { name: `${panel} navigation` });
      await expect(nav.getByRole("link", { name: "Dashboard" })).toHaveAttribute(
        "aria-current",
        "page",
      );
      expect(errors).toEqual([]);
    });
  }
});

test("unknown routes show the custom 404 page", async ({ page }) => {
  const response = await page.goto("/en/this-page-does-not-exist");

  expect(response?.status()).toBe(404);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Page not found");
  await expect(page.getByRole("link", { name: "Go to homepage" })).toBeVisible();
});

test("internal links on every page resolve and use the right URL shape", async ({
  page,
  request,
}, testInfo) => {
  test.skip(testInfo.project.name !== "desktop", "Link targets do not depend on the viewport.");
  const pages = ["", "/login", "/register", "/forgot-password", "/reset-password"].flatMap(
    (path) => [`/bn${path}`, `/en${path}`],
  );
  pages.push("/student", "/admin", "/marketing");
  const targets = new Set<string>();

  for (const path of pages) {
    await page.goto(path);
    // Ordinary links (the language switcher is checked separately: it points to /{lang}/... on purpose).
    const hrefs = await page
      .locator("a[href^='/']:not([hreflang])")
      .evaluateAll((links) => links.map((link) => link.getAttribute("href") ?? ""));
    for (const href of hrefs) {
      const target = href.split("#")[0] || "/";
      // Panels keep unprefixed URLs; public/auth links always carry the language.
      expect(target, `link on ${path}`).not.toMatch(PREFIXED_PANEL_PATH);
      if (!PANEL_PATH.test(target)) {
        expect(target, `link on ${path}`).toMatch(/^\/(bn|en)(\/|$)/);
      }
      targets.add(target);
    }
  }

  for (const target of targets) {
    const response = await request.get(target);
    expect(response.status(), `link target ${target}`).toBeLessThan(400);
  }
});
