import { expect, test } from "@playwright/test";

/**
 * Frontend ↔ API integration. Requires the API at NEXT_PUBLIC_API_BASE_URL with healthy
 * PostgreSQL and Redis (see infrastructure/README.md). Run with `npm run test:e2e:api`.
 */
test.describe("API connection check (/dev/health)", () => {
  test("server-side and browser-side calls reach the API", async ({ page, context, baseURL }) => {
    // The labels below are English; the default language is a platform setting.
    await context.addCookies([{ name: "lp_locale", value: "en", url: baseURL! }]);
    const errors: string[] = [];
    page.on("console", (message) => {
      if (message.type() === "error") errors.push(message.text());
    });
    page.on("pageerror", (error) => errors.push(error.message));

    await page.goto("/dev/health");
    await expect(
      page.getByRole("heading", { level: 1, name: "API connection check" }),
    ).toBeVisible();

    // Server → API: rendered by the Next.js server through the server API client.
    const server = page.getByTestId("server-check");
    await expect(server.getByText("LearningPlatform.API")).toBeVisible();
    await expect(server.getByRole("list", { name: "Dependency checks" })).toContainText("postgres");
    await expect(server.getByRole("list", { name: "Dependency checks" })).toContainText("redis");
    await expect(server.getByText("Unhealthy")).toHaveCount(0);

    // Browser → API: a cross-origin call, so it only succeeds when CORS allows this origin.
    const browser = page.getByTestId("browser-check");
    const healthResponse = page.waitForResponse((response) =>
      response.url().endsWith("/api/v1/system/health"),
    );
    await browser.getByRole("button", { name: "Run browser check" }).click();
    const response = await healthResponse;

    expect(response.status()).toBe(200);
    const origin = new URL(page.url()).origin;
    expect(response.headers()["access-control-allow-origin"]).toBe(origin);
    expect(response.headers()["access-control-allow-credentials"]).toBe("true");
    await expect(browser.getByText("LearningPlatform.API")).toBeVisible();
    await expect(browser.getByRole("list", { name: "Dependency checks" })).toContainText("redis");
    await expect(browser.getByText("Unhealthy")).toHaveCount(0);

    expect(errors).toEqual([]);
  });
});

test.describe("Accept-Language on browser-side API calls", () => {
  for (const locale of ["bn", "en"] as const) {
    test(`a ${locale} page calls the API with Accept-Language: ${locale}`, async ({
      page,
      context,
      baseURL,
    }) => {
      await context.addCookies([{ name: "lp_locale", value: locale, url: baseURL! }]);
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
