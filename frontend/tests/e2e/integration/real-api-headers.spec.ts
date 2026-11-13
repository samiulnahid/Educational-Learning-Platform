import { expect, test } from "@playwright/test";

import {
  apiBaseUrl,
  collectCsp,
  expectApiHeaders,
  expectHeaders,
  expectNoCspReports,
  frontendCsp,
} from "./support/real-api";

/**
 * Real API + production frontend build: the security headers of both, exactly once, and the enforced frontend CSP
 * with the real API origin (S2.8 step 2). Anonymous requests only. The local setup is CROSS-ORIGIN (frontend and API
 * on different localhost ports): it proves the headers and the CSP with a cross-origin API, not the production
 * single-host layout (S2.8 G1), which is a Deployment Readiness check.
 */

test.describe.configure({ mode: "serial" });

test("API security headers exactly once on representative responses", async ({ request }) => {
  const api = apiBaseUrl();
  const cases: [string, string, number, Record<string, string>?][] = [
    ["GET", "/api/v1/system/info", 200],
    ["GET", "/api/v1/auth/csrf", 200],
    ["GET", "/api/v1/me", 401],
    ["GET", "/api/v1/does-not-exist", 404],
    ["POST", "/api/v1/auth/logout", 403], // the Origin check (no Origin header)
    ["POST", "/api/v1/auth/logout", 403, { Origin: "http://localhost:15400" }], // Origin ok, no CSRF token
    ["GET", "/health/live", 200],
  ];
  for (const [method, path, status, headers] of cases) {
    const response = await request.fetch(`${api}${path}`, { method, headers, maxRedirects: 0 });
    expect(response.status(), `${method} ${path}`).toBe(status);
    expectApiHeaders(response, `${method} ${path}`);
    // HTTP and the Development environment: no HSTS here (it is an HTTPS-only, non-Development header).
    expectHeaders(response, `${method} ${path}`, { "strict-transport-security": null });
  }
});

test("frontend headers: one enforced CSP with the real API origin, no Report-Only", async ({
  request,
}) => {
  const expected = frontendCsp(apiBaseUrl());
  const page = await request.get("/en", { maxRedirects: 0 });
  const asset = /\/_next\/static\/[^"']+\.js/.exec(await page.text())?.[0];
  expect(asset).toBeTruthy();
  for (const [path, status] of [
    ["/en", 200],
    ["/bn/login", 200],
    ["/en/no-such-page", 404],
    [asset!, 200],
    ["/", 307],
  ] as const) {
    const response = await request.get(path, { maxRedirects: 0 });
    expect(response.status(), path).toBe(status);
    expectHeaders(response, path, {
      "content-security-policy": expected,
      "content-security-policy-report-only": null,
      "x-frame-options": "DENY",
      "x-content-type-options": "nosniff",
      "referrer-policy": "strict-origin-when-cross-origin",
    });
  }
});

test("public pages talk to the real API without CSP violations", async ({ page }) => {
  const collected = await collectCsp(page);
  for (const path of ["/bn", "/en/login", "/en/forgot-password", "/dev/health"]) {
    await page.goto(path);
    await page.waitForLoadState("networkidle");
  }
  await expectNoCspReports(page, collected);
});
