import { defineConfig, devices } from "@playwright/test";
import { DEFAULT_E2E_PORT, resolvePort } from "./scripts/ports.mjs";

const PORT = resolvePort("E2E_PORT", DEFAULT_E2E_PORT);
const baseURL = `http://localhost:${PORT}`;

/**
 * Tests run against a production build (`next build` + `next start`) on a dedicated port
 * (E2E_PORT, default in scripts/ports.mjs), so they never collide with a running `npm run dev`.
 *
 * - `desktop`, `mobile` (`npm run test:e2e`): smoke tests; no API needed.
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
    { name: "desktop", testIgnore: "integration/**", use: { ...devices["Desktop Chrome"] } },
    { name: "mobile", testIgnore: "integration/**", use: { ...devices["Pixel 7"] } },
    { name: "integration", testMatch: "integration/**", use: { ...devices["Desktop Chrome"] } },
  ],
  webServer: {
    command: `npm run build && npm run start -- --port ${PORT}`,
    url: baseURL,
    timeout: 240_000,
    reuseExistingServer: false,
    // Builds the /dev pages into this production build (they 404 in normal production builds).
    env: { ENABLE_DEV_PAGES: "true" },
  },
});
