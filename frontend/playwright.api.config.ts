import { defineConfig, devices } from "@playwright/test";
import { DEFAULT_E2E_PORT, resolvePort } from "./scripts/ports.mjs";

const PORT = resolvePort("E2E_PORT", DEFAULT_E2E_PORT);
const baseURL = `http://localhost:${PORT}`;

/**
 * `npm run test:e2e:api`: frontend ↔ REAL API tests (tests/e2e/integration/). The production build
 * uses NEXT_PUBLIC_API_BASE_URL from the environment or frontend/.env.local; the API must be running
 * there and allow this server's origin (http://localhost:E2E_PORT) in CORS. No stub is involved.
 * Without LP_IT_ACCOUNTS only anonymous, read-only checks run; with it (fake accounts of a DISPOSABLE database only,
 * S2.8) the authenticated specs also sign in and change and restore a role mapping (frontend/README.md).
 */
export default defineConfig({
  testDir: "./tests/e2e/integration",
  // One worker (S2.8): the real API's rate limits and TOTP replay protection stay on, so tests sign in one at a time.
  fullyParallel: false,
  workers: 1,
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
