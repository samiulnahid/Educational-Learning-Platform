import { expect, test } from "@playwright/test";

/**
 * Frontend ↔ API integration. Requires the API at NEXT_PUBLIC_API_BASE_URL with healthy
 * PostgreSQL and Redis (see infrastructure/README.md). Run with `npm run test:e2e:api`.
 */
test.describe("API connection check (/dev/health)", () => {
  test("server-side and browser-side calls reach the API", async ({ page }) => {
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
