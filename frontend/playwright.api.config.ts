import { defineConfig, devices } from "@playwright/test";
import { DEFAULT_E2E_PORT, resolvePort } from "./scripts/ports.mjs";

const PORT = resolvePort("E2E_PORT", DEFAULT_E2E_PORT);
const baseURL = `http://localhost:${PORT}`;

/**
 * `npm run test:e2e:api`: frontend ↔ REAL API tests (tests/e2e/integration/). The production build
 * uses NEXT_PUBLIC_API_BASE_URL from the environment or frontend/.env.local; the API must be running
 * there and allow this server's origin (http://localhost:E2E_PORT) in CORS. No stub is involved.
 * Read-only: anonymous requests only.
 */
export default defineConfig({
  testDir: "./tests/e2e/integration",
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [["list"], ["html", { open: "never" }]] : "list",
  use: {
    baseURL,
    trace: "retain-on-failure",
  },
  projects: [{ name: "integration", use: { ...devices["Desktop Chrome"] } }],
  webServer: {
    command: `npm run build && npm run start -- --port ${PORT}`,
    url: baseURL,
    timeout: 240_000,
    reuseExistingServer: false,
    env: {
      ENABLE_DEV_PAGES: "true",
      LOCALE_FALLBACK: "bn",
    },
  },
});
