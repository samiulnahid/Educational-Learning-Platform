import { defineConfig, devices } from "@playwright/test";
import { DEFAULT_E2E_PORT, resolvePort } from "./scripts/ports.mjs";

const PORT = resolvePort("E2E_PORT", DEFAULT_E2E_PORT);
const baseURL = `http://localhost:${PORT}`;

/**
 * Tests run against a production build (`next build` + `next start`) on a dedicated port
 * (E2E_PORT, default in scripts/ports.mjs), so they never collide with a running `npm run dev`.
 *
 * - `desktop`, `mobile` (`npm run test:e2e`): smoke and bilingual (i18n) tests; no API needed.
 * - `proxy` (`npm run test:e2e`): language routing checked at the HTTP level (request API, no browser).
 * - `integration` (`npm run test:e2e:api`): frontend ↔ API tests; the API must be running at
 *   NEXT_PUBLIC_API_BASE_URL and allow this server's origin (http://localhost:E2E_PORT) in CORS.
 */
export default defineConfig({
  testDir: "./tests/e2e",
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
    { name: "integration", testMatch: "integration/**", use: { ...devices["Desktop Chrome"] } },
  ],
  webServer: {
    command: `npm run build && npm run start -- --port ${PORT}`,
    url: baseURL,
    timeout: 240_000,
    reuseExistingServer: false,
    // Builds the /dev pages into this production build (they 404 in normal production builds).
    env: {
      ENABLE_DEV_PAGES: "true",
      // The tests expect bn as the default (equal to the initial platform default). The proxy uses it
      // when the API is not running; with the API, its platform setting (bn) is used.
      LOCALE_FALLBACK: "bn",
    },
  },
});
