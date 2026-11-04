import { expect, test } from "@playwright/test";

import { catalogs, format, isMobile, LOCALES, trackBrowserErrors, useLocale } from "./support/i18n";

/**
 * Smoke tests for every existing page and its interactions, run in Bangla and English. Expected
 * texts come from the message catalogs; a few literal English anchors at the end guard the catalogs
 * themselves. Public/auth pages use /{locale}/... URLs, panels the `lp_locale` cookie.
 */

/** Panel/dev URLs: /student, /admin/x, /marketing?y (never with a language prefix). */
const PANEL_PATH = /^\/(student|admin|marketing|dev)(\/|$|\?)/;
const PREFIXED_PANEL_PATH = /^\/(bn|en)\/(student|admin|marketing|dev)(\/|$|\?)/;

for (const locale of LOCALES) {
  const { auth, common, navigation, public: home } = catalogs[locale];

  test.describe(`${locale}: public website`, () => {
    test("homepage renders hero, sections and footer", async ({ page }) => {
      const errors = trackBrowserErrors(page);
      await page.goto(`/${locale}`);

      await expect(page.getByRole("heading", { level: 1 })).toHaveText(home.hero.title);
      for (const heading of [
        home.intro.title,
        home.benefits.title,
        home.features.title,
        home.cta.title,
      ]) {
        await expect(page.getByRole("heading", { level: 2, name: heading })).toBeVisible();
      }
      await expect(page.getByRole("contentinfo")).toBeVisible();
      expect(errors).toEqual([]);
    });

    test("header navigation works on every screen size", async ({ page }) => {
      const errors = trackBrowserErrors(page);
      await page.goto(`/${locale}`);

      if (isMobile(page)) {
        await page.getByRole("button", { name: navigation.public.openMenu }).click();
        const drawer = page.getByRole("dialog", { name: navigation.public.menuTitle });
        await expect(drawer).toBeVisible();
        await drawer
          .getByRole("navigation", { name: navigation.public.mobileLabel })
          .getByRole("link", { name: navigation.public.features })
          .click();
        await expect(drawer).toBeHidden();
      } else {
        await page
          .getByRole("navigation", { name: navigation.public.mainLabel })
          .getByRole("link", { name: navigation.public.features })
          .click();
      }
      await expect(page).toHaveURL(new RegExp(`/${locale}#features$`));
      expect(errors).toEqual([]);
    });

    test("mobile drawer closes with its close button", async ({ page }) => {
      test.skip(!isMobile(page), "The drawer exists on small screens only.");
      const errors = trackBrowserErrors(page);
      await page.goto(`/${locale}`);

      await page.getByRole("button", { name: navigation.public.openMenu }).click();
      const drawer = page.getByRole("dialog", { name: navigation.public.menuTitle });
      await expect(drawer).toBeVisible();
      await drawer.getByRole("button", { name: common.actions.close }).click();
      await expect(drawer).toBeHidden();
      expect(errors).toEqual([]);
    });
  });

  test.describe(`${locale}: auth pages`, () => {
    for (const [path, texts] of [
      ["/login", auth.login],
      ["/register", auth.register],
      ["/forgot-password", auth.forgotPassword],
      ["/reset-password", auth.resetPassword],
    ] as const) {
      test(`${path} renders a disabled form with a notice`, async ({ page }) => {
        const errors = trackBrowserErrors(page);
        await page.goto(`/${locale}${path}`);

        await expect(page.getByRole("heading", { level: 1 })).toHaveText(texts.title);
        await expect(page.getByText(auth.shared.unavailableTitle)).toBeVisible();
        const form = page.getByRole("form", { name: texts.formLabel });
        await expect(form.getByRole("button", { name: texts.submit })).toBeDisabled();
        expect(errors).toEqual([]);
      });
    }
  });

  test.describe(`${locale}: panels`, () => {
    for (const area of ["student", "admin", "marketing"] as const) {
      const panel = navigation.panels[area];

      test(`${area} panel: navigation, aria-current and breadcrumbs`, async ({
        page,
        context,
        baseURL,
      }) => {
        await useLocale(context, baseURL, locale);
        const errors = trackBrowserErrors(page);
        await page.goto(`/${area}`);

        await expect(page).toHaveURL(new RegExp(`/${area}$`)); // stays unprefixed
        await expect(page.locator("html")).toHaveAttribute("lang", locale);
        await expect(page.getByRole("heading", { level: 1 })).toHaveText(
          navigation.panels.dashboard,
        );

        const breadcrumb = page.getByRole("navigation", { name: common.a11y.breadcrumb });
        await expect(breadcrumb.getByRole("link", { name: panel })).toHaveAttribute(
          "href",
          `/${area}`,
        );
        await expect(breadcrumb.locator('[aria-current="page"]')).toHaveText(
          navigation.panels.dashboard,
        );

        const navLabel = format(navigation.panels.navigationLabel, { panel });
        if (isMobile(page)) {
          await page.getByRole("button", { name: navigation.panels.openNavigation }).click();
          await expect(page.getByRole("dialog", { name: navLabel })).toBeVisible();
        }
        const nav = page.getByRole("navigation", { name: navLabel });
        await expect(nav.getByRole("link", { name: navigation.panels.dashboard })).toHaveAttribute(
          "aria-current",
          "page",
        );

        if (isMobile(page)) {
          const drawer = page.getByRole("dialog", { name: navLabel });
          await drawer.getByRole("button", { name: common.actions.close }).click();
          await expect(drawer).toBeHidden();
        }
        expect(errors).toEqual([]);
      });
    }
  });

  test(`${locale}: unknown routes show the custom 404 page with a working home link`, async ({
    page,
  }) => {
    const errors = trackBrowserErrors(page, { allowFailedResources: true });
    const response = await page.goto(`/${locale}/this-page-does-not-exist`);

    expect(response?.status()).toBe(404);
    await expect(page.locator("html")).toHaveAttribute("lang", locale);
    await expect(page.getByRole("heading", { level: 1 })).toHaveText(common.notFound.title);
    await page.getByRole("link", { name: common.notFound.home }).click();
    await expect(page).toHaveURL(new RegExp(`/${locale}$`));
    await expect(page.getByRole("heading", { level: 1 })).toHaveText(home.hero.title);
    expect(errors).toEqual([]);
  });
}

// Literal English anchors: they fail if a catalog text changes by accident (the tests above would
// follow the catalog). Kept deliberately small.
test.describe("English anchors", () => {
  test("key English texts are unchanged", async ({ page }) => {
    await page.goto("/en");
    await expect(page.getByRole("heading", { level: 1 })).toHaveText(
      "Learn with clarity, one topic at a time",
    );
    await page.goto("/en/login");
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("Log in");
    await expect(page.getByText("Accounts are not available yet")).toBeVisible();
    await page.goto("/en/this-page-does-not-exist");
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("Page not found");
  });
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
