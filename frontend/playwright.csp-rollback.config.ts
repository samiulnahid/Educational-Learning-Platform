import { defineConfig, devices } from "@playwright/test";
import {
  DEFAULT_CSP_ROLLBACK_PORT,
  DEFAULT_CSP_ROLLBACK_STUB_PORT,
  resolvePort,
} from "./scripts/ports.mjs";

const PORT = resolvePort("CSP_ROLLBACK_PORT", DEFAULT_CSP_ROLLBACK_PORT);
const STUB_PORT = resolvePort("CSP_ROLLBACK_STUB_PORT", DEFAULT_CSP_ROLLBACK_STUB_PORT);
const baseURL = `http://localhost:${PORT}`;
const stubApiUrl = `http://localhost:${STUB_PORT}`;

/**
 * `npm run test:e2e:csp-rollback` (S2.7 step 3, D-B): a production build made with the rollback switch
 * `FRONTEND_CSP_MODE=report-only`, checked against the exact accepted step 2 headers (full policy as Report-Only, only
 * `frame-ancestors 'none'` enforced) and against report-only behaviour (violations reported, nothing blocked).
 *
 * It builds into the same `.next` directory as `npm run test:e2e`, so never run the two at the same time; run
 * `test:e2e` again afterwards if its build is needed (it rebuilds anyway). Own ports (CSP_ROLLBACK_PORT,
 * CSP_ROLLBACK_STUB_PORT) and the TEST-ONLY stub API, as `test:e2e`.
 */
export default defineConfig({
  testDir: "./tests/e2e-csp-rollback",
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [["list"], ["html", { open: "never" }]] : "list",
  use: { baseURL, trace: "retain-on-failure" },
  projects: [
    { name: "desktop", use: { ...devices["Desktop Chrome"] } },
    { name: "mobile", use: { ...devices["Pixel 7"] } },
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
        FRONTEND_CSP_MODE: "report-only",
        LOCALE_FALLBACK: "bn",
        NEXT_PUBLIC_API_BASE_URL: stubApiUrl,
        API_INTERNAL_URL: "",
      },
    },
  ],
});
