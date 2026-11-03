import { defineConfig, devices } from "@playwright/test";
import { DEFAULT_E2E_PORT, resolvePort } from "./scripts/ports.mjs";

const PORT = resolvePort("E2E_PORT", DEFAULT_E2E_PORT);
const baseURL = `http://localhost:${PORT}`;

/**
 * Smoke tests run against a production build (`next build` + `next start`) on a dedicated port
 * (E2E_PORT, default in scripts/ports.mjs), so they never collide with a running `npm run dev`.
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
    { name: "desktop", use: { ...devices["Desktop Chrome"] } },
    { name: "mobile", use: { ...devices["Pixel 7"] } },
  ],
  webServer: {
    command: `npm run build && npm run start -- --port ${PORT}`,
    url: baseURL,
    timeout: 240_000,
    reuseExistingServer: false,
  },
});
