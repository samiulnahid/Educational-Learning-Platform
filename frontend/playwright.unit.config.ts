import { defineConfig } from "@playwright/test";

/**
 * `npm run test:unit`: fast logic tests in Node with the Playwright test runner (no browser, no web
 * server, no API). They exercise modules such as the API client's CSRF and refresh handling against
 * an in-memory fake `fetch`. Browser and HTTP-level tests live in playwright.config.ts.
 */
export default defineConfig({
  testDir: "./tests/unit",
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  reporter: "list",
});
