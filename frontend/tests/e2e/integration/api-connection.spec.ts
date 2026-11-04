import { expect, test } from "@playwright/test";

import { catalogs, LOCALES, trackBrowserErrors, useLocale } from "../support/i18n";
import { collectPageTexts, leftoversFor } from "../support/page-texts";

/**
 * Frontend ↔ API integration, in both languages. Requires the API at NEXT_PUBLIC_API_BASE_URL with
 * healthy PostgreSQL and Redis (see infrastructure/README.md). Run with `npm run test:e2e:api`.
 * Read-only: nothing is written to the API or the database.
 */
for (const locale of LOCALES) {
  test.describe(`${locale}: API connection check (/dev/health)`, () => {
    test("server-side and browser-side calls reach the API", async ({ page, context, baseURL }) => {
      const { dev } = catalogs[locale];
      const result = dev.health.result;
      await useLocale(context, baseURL, locale);
      const errors = trackBrowserErrors(page);

      await page.goto("/dev/health");
      await expect(page.getByRole("heading", { level: 1, name: dev.health.title })).toBeVisible();

      // Server → API: rendered by the Next.js server through the server API client.
      const server = page.getByTestId("server-check");
      await expect(server.getByText("LearningPlatform.API")).toBeVisible();
      for (const label of [
        result.service,
        result.version,
        result.serverTime,
        result.dependencies,
      ]) {
        await expect(server.getByText(label, { exact: true })).toBeVisible();
      }
      const serverChecks = server.getByRole("list", { name: result.checksLabel });
      await expect(serverChecks).toContainText("postgres");
      await expect(serverChecks).toContainText("redis");
      await expect(server.getByText(result.states.Unhealthy, { exact: true })).toHaveCount(0);
      await expect(server.getByText(result.states.Healthy, { exact: true }).first()).toBeVisible();

      // Browser → API: a cross-origin call, so it only succeeds when CORS allows this origin.
      const browser = page.getByTestId("browser-check");
      const healthResponse = page.waitForResponse((response) =>
        response.url().endsWith("/api/v1/system/health"),
      );
      await browser.getByRole("button", { name: dev.health.browser.run }).click();
      const response = await healthResponse;

      expect(response.status()).toBe(200);
      const origin = new URL(page.url()).origin;
      expect(response.headers()["access-control-allow-origin"]).toBe(origin);
      expect(response.headers()["access-control-allow-credentials"]).toBe("true");
      await expect(browser.getByText("LearningPlatform.API")).toBeVisible();
      await expect(browser.getByRole("list", { name: result.checksLabel })).toContainText("redis");
      await expect(browser.getByText(result.states.Unhealthy, { exact: true })).toHaveCount(0);
      await expect(
        browser.getByRole("button", { name: dev.health.browser.runAgain }),
      ).toBeVisible();

      // The success state, with both results, contains no text of the other language.
      expect(leftoversFor(locale, "/dev/health", await collectPageTexts(page, locale))).toEqual([]);
      expect(errors).toEqual([]);
    });
  });
}

test("the proxy uses the platform default language reported by the API", async ({
  page,
  request,
}) => {
  // The API URL as the browser uses it, from a real browser-side call.
  await page.goto("/dev/health");
  const healthResponse = page.waitForResponse((response) =>
    response.url().endsWith("/api/v1/system/health"),
  );
  await page.getByTestId("browser-check").getByRole("button").click();
  const apiOrigin = new URL((await healthResponse).url()).origin;

  const settings = await request.get(`${apiOrigin}/api/v1/localization`);
  expect(settings.status()).toBe(200);
  const { defaultLanguage } = (await settings.json()) as { defaultLanguage: string };
  expect(LOCALES).toContain(defaultLanguage);

  // No cookie and no Accept-Language: the platform default decides.
  const redirect = await request.get("/", { maxRedirects: 0, headers: { "accept-language": "" } });
  expect(redirect.status()).toBe(307);
  expect(redirect.headers()["location"]).toBe(`/${defaultLanguage}`);
});

test.describe("Accept-Language on browser-side API calls", () => {
  for (const locale of LOCALES) {
    test(`a ${locale} page calls the API with Accept-Language: ${locale}`, async ({
      page,
      context,
      baseURL,
    }) => {
      await useLocale(context, baseURL, locale);
      await page.goto("/dev/health");
      await expect(page.locator("html")).toHaveAttribute("lang", locale);

      const requestPromise = page.waitForRequest((request) =>
        request.url().endsWith("/api/v1/system/health"),
      );
      const responsePromise = page.waitForResponse((response) =>
        response.url().endsWith("/api/v1/system/health"),
      );
      await page.getByTestId("browser-check").getByRole("button").click();
      const request = await requestPromise;
      const response = await responsePromise;

      expect(request.headers()["accept-language"]).toBe(locale);
      expect(response.headers()["content-language"]).toBe(locale);
    });
  }
});
