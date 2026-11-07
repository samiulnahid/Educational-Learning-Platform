import { defineConfig, devices } from "@playwright/test";
import { DEFAULT_E2E_PORT, DEFAULT_STUB_API_PORT, resolvePort } from "./scripts/ports.mjs";

const PORT = resolvePort("E2E_PORT", DEFAULT_E2E_PORT);
const STUB_PORT = resolvePort("STUB_API_PORT", DEFAULT_STUB_API_PORT);
const baseURL = `http://localhost:${PORT}`;
// "localhost", like the site: cookies are per host, so the stub's cookies reach the Next.js server.
const stubApiUrl = `http://localhost:${STUB_PORT}`;

/**
 * `npm run test:e2e`: tests against a production build (`next build` + `next start`) on a dedicated
 * port (E2E_PORT), so they never collide with a running `npm run dev`.
 *
 * The build talks to the TEST-ONLY stub API (tests/e2e/support/stub-api.mjs, STUB_API_PORT), started
 * first, so signed-in pages can be tested without a database. It is never used outside these tests.
 *
 * - `desktop`, `mobile`: smoke, bilingual (i18n) and authentication tests in the browser.
 * - `proxy`: language routing and the session redirect at the HTTP level (request API, no browser).
 *
 * The frontend ↔ real API tests have their own config: playwright.api.config.ts (`test:e2e:api`).
 */
export default defineConfig({
  testDir: "./tests/e2e",
  testIgnore: ["integration/**"],
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [["list"], ["html", { open: "never" }]] : "list",
  use: {
    baseURL,
    trace: "retain-on-failure",
  },
  projects: [
    {
      name: "desktop",
      testIgnore: ["integration/**", "proxy.spec.ts"],
      use: { ...devices["Desktop Chrome"] },
    },
    {
      name: "mobile",
      testIgnore: ["integration/**", "proxy.spec.ts"],
      use: { ...devices["Pixel 7"] },
    },
    { name: "proxy", testMatch: "proxy.spec.ts" },
  ],
  webServer: [
    {
      command: "node tests/e2e/support/stub-api.mjs",
      url: `${stubApiUrl}/__stub/health`,
      timeout: 30_000,
      reuseExistingServer: false,
      env: {
        LP_STUB_API: "test-only",
        STUB_API_PORT: String(STUB_PORT),
        STUB_FRONTEND_ORIGIN: baseURL,
      },
    },
    {
      command: `npm run build && npm run start -- --port ${PORT}`,
      url: baseURL,
      timeout: 240_000,
      reuseExistingServer: false,
      env: {
        // Builds the /dev pages into this production build (they 404 in normal production builds).
        ENABLE_DEV_PAGES: "true",
        // The tests expect bn as the default (the stub's platform default and LOCALE_FALLBACK).
        LOCALE_FALLBACK: "bn",
        // Environment variables win over frontend/.env.local: this build only knows the stub.
        NEXT_PUBLIC_API_BASE_URL: stubApiUrl,
        API_INTERNAL_URL: "",
      },
    },
  ],
});
