import { expect, test, type Locator } from "@playwright/test";

import {
  catalogs,
  isMobile,
  LOCALES,
  trackBrowserErrors,
  useLocale,
  type Locale,
} from "./support/i18n";
import { collectPageTexts, escapeRegExp, leftoversFor, SITE_NAME } from "./support/page-texts";
import { openPage } from "./support/stub";

/**
 * Translated page content (F4.4) and error states (F4.5). Expected texts are read from the message
 * catalogs, so the tests follow wording changes. For every page in both languages they check that
 * no text of the other language is left: visible and screen-reader text, aria-label/title/alt/
 * placeholder attributes, the document title, the meta description and og:description, and open
 * mobile drawers. Panels sign in first (test-only stub API).
 */

/** Every page, with the start of its document title in the given language. */
function pagesFor(locale: Locale) {
  const { auth, dev, navigation } = catalogs[locale];
  return [
    { path: `/${locale}`, title: SITE_NAME, exactTitle: true },
    { path: `/${locale}/login`, title: auth.login.metaTitle },
    { path: `/${locale}/register`, title: auth.register.metaTitle },
    { path: `/${locale}/forgot-password`, title: auth.forgotPassword.metaTitle },
    { path: `/${locale}/reset-password`, title: auth.resetPassword.metaTitle },
    { path: `/${locale}/accept-invitation`, title: auth.acceptInvitation.metaTitle },
    // A layout's title.template does not apply to the page in its own segment (Next.js rule).
    { path: "/student", title: navigation.panels.dashboard, drawer: true },
    { path: "/admin", title: navigation.panels.dashboard, drawer: true },
    { path: "/marketing", title: navigation.panels.dashboard, drawer: true },
    {
      path: "/student/security",
      // A child page: the panel layout's title.template ("%s · Panel | Site") applies.
      title: `${catalogs[locale].account.security.metaTitle} · ${navigation.panels.student}`,
      drawer: true,
    },
    {
      path: "/admin/security",
      // A child page: the panel layout's title.template ("%s · Panel | Site") applies.
      title: `${catalogs[locale].account.security.metaTitle} · ${navigation.panels.admin}`,
      drawer: true,
    },
    {
      path: "/marketing/security",
      // A child page: the panel layout's title.template ("%s · Panel | Site") applies.
      title: `${catalogs[locale].account.security.metaTitle} · ${navigation.panels.marketing}`,
      drawer: true,
    },
    // The dev layout's plain-string title replaces the root title template (pre-existing).
    { path: "/dev/health", title: dev.health.metaTitle, exactTitle: true },
    // Known F4.3 gap: not-found.tsx metadata is not applied, so the 404 title is the site name.
    // The page text itself is translated (heading checked in i18n.spec.ts).
    { path: `/${locale}/no-such-page`, title: SITE_NAME, exactTitle: true },
  ];
}

/**
 * A network error shows its stable code and a support reference (the request's correlation ID),
 * both marked translate="no"; the "Reference" label is translated.
 */
async function expectCodeAndReference(alert: Locator, locale: Locale) {
  await expect(
    alert.locator('code[translate="no"]', { hasText: /^client.network_error$/ }),
  ).toHaveCount(1);
  const label = catalogs[locale].common.states.reference.split("<code>")[0] ?? "";
  await expect(alert.getByText(label.trim(), { exact: false })).toBeVisible();
  await expect(alert.locator('code[translate="no"]', { hasText: /^[0-9a-f]{32}$/ })).toHaveCount(1);
}

/** The site description with the class range, as the root layout renders it. */
function siteDescription(locale: Locale) {
  const [from, to] = locale === "bn" ? ["5ম", "12শ"] : ["5", "12"];
  return catalogs[locale].common.site.description.replace("{from}", from).replace("{to}", to);
}

test.describe("Bangla pages", () => {
  const { auth, navigation, public: home } = catalogs.bn;

  test("home page shows Bangla content and class labels", async ({ page }) => {
    await page.goto("/bn");
    await expect(page.getByRole("heading", { level: 1 })).toHaveText(home.hero.title);
    await expect(page.getByRole("heading", { level: 2, name: home.cta.title })).toBeVisible();
    for (const label of ["5ম শ্রেণি", "6ষ্ঠ শ্রেণি", "10ম শ্রেণি", "12শ শ্রেণি"]) {
      await expect(page.getByText(label, { exact: true })).toBeVisible();
    }
  });

  test("auth pages show Bangla headings", async ({ page }) => {
    for (const [path, texts] of [
      ["/bn/login", auth.login],
      ["/bn/register", auth.register],
      ["/bn/forgot-password", auth.forgotPassword],
      ["/bn/reset-password", auth.resetPassword],
      ["/bn/accept-invitation", auth.acceptInvitation],
    ] as const) {
      await page.goto(path);
      await expect(page.getByRole("heading", { level: 1 }), path).toHaveText(texts.title);
    }
  });

  test("panels show Bangla dashboards", async ({ page }) => {
    for (const path of ["/student", "/admin", "/marketing"]) {
      await openPage(page, path, "bn");
      await expect(page.getByRole("heading", { level: 1 }), path).toHaveText(
        navigation.panels.dashboard,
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
      await openPage(page, path, "bn");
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

for (const locale of LOCALES) {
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
        await openPage(page, path, locale);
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
      // Walks every page (each panel page signs in first) and opens the mobile drawers.
      test.slow();
      await useLocale(context, baseURL, locale);
      for (const { path, drawer } of pagesFor(locale)) {
        await openPage(page, path, locale);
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

  // The real ErrorState, reached through real failures: these projects run without the API, so
  // both API calls of /dev/health fail with a network error (the integration project covers success).
  test(`${locale}: /dev/health shows translated error states when the API is unreachable`, async ({
    page,
    context,
    baseURL,
  }) => {
    const { common, dev } = catalogs[locale];
    await useLocale(context, baseURL, locale);
    const errors = trackBrowserErrors(page, { allowFailedResources: true });
    await page.goto("/dev/health");
    await page.waitForLoadState("networkidle");

    const server = page.getByTestId("server-check");
    test.skip(
      (await server.getByRole("alert").count()) === 0,
      "The API is reachable; the success state is covered by the integration project.",
    );
    const serverAlert = server.getByRole("alert");
    await expect(serverAlert.getByRole("heading", { level: 3 })).toHaveText(
      dev.health.server.errorTitle,
    );
    await expect(serverAlert).toContainText(common.apiErrors.client_network_error);
    await expectCodeAndReference(serverAlert, locale);

    const browser = page.getByTestId("browser-check");
    await browser.getByRole("button", { name: dev.health.browser.run }).click();
    const browserAlert = browser.getByRole("alert");
    await expect(browserAlert.getByRole("heading", { level: 3 })).toHaveText(
      dev.health.browser.errorTitle,
    );
    await expect(browserAlert).toContainText(common.apiErrors.client_network_error);
    await expectCodeAndReference(browserAlert, locale);

    // Retrying keeps the translated error state, and the button now offers to run again.
    await browserAlert.getByRole("button", { name: common.actions.tryAgain }).click();
    await expect(browser.getByRole("button", { name: dev.health.browser.runAgain })).toBeEnabled();
    await expect(browser.getByRole("alert")).toContainText(common.apiErrors.client_network_error);

    expect(leftoversFor(locale, "/dev/health", await collectPageTexts(page, locale))).toEqual([]);
    expect(errors).toEqual([]);
  });
}
