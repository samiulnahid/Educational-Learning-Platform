import { expect, test, type APIResponse, type Page } from "@playwright/test";

import { DEFAULT_CSP_ROLLBACK_STUB_PORT, resolvePort } from "../../scripts/ports.mjs";

/**
 * S2.7 step 3, rollback (D-B): this build is made with `FRONTEND_CSP_MODE=report-only`
 * (playwright.csp-rollback.config.ts). It must restore the accepted step 2 behaviour exactly: the full policy as
 * `Content-Security-Policy-Report-Only`, only `frame-ancestors 'none'` enforced, on pages, redirects, 404s, static
 * assets and the icon; violations are reported (disposition `report`) and nothing is blocked.
 */

const STUB_ORIGIN = `http://localhost:${resolvePort("CSP_ROLLBACK_STUB_PORT", DEFAULT_CSP_ROLLBACK_STUB_PORT)}`;
const REPORT_ONLY =
  "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; " +
  `img-src 'self'; font-src 'self'; connect-src 'self' ${STUB_ORIGIN}; object-src 'none'; ` +
  "base-uri 'none'; form-action 'self'; manifest-src 'self'; worker-src 'none'";
const STEP_2_HEADERS: [string, string][] = [
  ["content-security-policy", "frame-ancestors 'none'"],
  ["content-security-policy-report-only", REPORT_ONLY],
  ["x-frame-options", "DENY"],
  ["x-content-type-options", "nosniff"],
  ["referrer-policy", "strict-origin-when-cross-origin"],
];

function expectStep2Headers(response: APIResponse, label: string) {
  const all = response.headersArray();
  for (const [name, value] of STEP_2_HEADERS) {
    const values = all.filter((h) => h.name.toLowerCase() === name).map((h) => h.value);
    expect(values, `${name} on ${label}`).toEqual([value]);
  }
}

async function collectViolations(page: Page) {
  const violations: string[] = [];
  await page.exposeBinding("__lpCspViolation", (_source, value: string) => {
    violations.push(value);
  });
  await page.addInitScript(() => {
    document.addEventListener("securitypolicyviolation", (event) => {
      void (
        window as unknown as { __lpCspViolation: (value: string) => Promise<void> }
      ).__lpCspViolation(`${event.effectiveDirective}:${event.blockedURI}:${event.disposition}`);
    });
  });
  return violations;
}

test("the exact step 2 headers on pages, redirects, 404s, static assets and the icon", async ({
  request,
}) => {
  const page = await request.get("/bn", { maxRedirects: 0 });
  expect(page.status()).toBe(200);
  expectStep2Headers(page, "a page");

  const asset = /\/_next\/static\/[^"']+\.js/.exec(await page.text())?.[0];
  expect(asset).toBeTruthy();
  const assetResponse = await request.get(asset!, { maxRedirects: 0 });
  expect(assetResponse.status()).toBe(200);
  expectStep2Headers(assetResponse, "a static asset");

  for (const [path, status] of [
    ["/", 307],
    ["/student", 307],
    ["/en/login", 200],
    ["/bn/does-not-exist", 404],
    ["/icon.svg", 200],
  ] as const) {
    const response = await request.get(path, { maxRedirects: 0 });
    expect(response.status(), path).toBe(status);
    expectStep2Headers(response, path);
  }
});

test("Report-Only again: a data: image and eval are reported but not blocked", async ({ page }) => {
  const violations = await collectViolations(page);
  await page.goto("/en");
  const loaded = await page.evaluate(
    () =>
      new Promise<boolean>((resolve) => {
        const image = new Image();
        image.onload = () => resolve(image.naturalWidth > 0);
        image.onerror = () => resolve(false);
        image.src =
          "data:image/gif;base64,R0lGODlhAQABAIAAAP///wAAACH5BAEAAAAALAAAAAABAAEAAAICRAEAOw==";
      }),
  );
  expect(loaded, "Report-Only must not block").toBe(true);

  await page.route("**/__csp-eval-probe.js", (route) =>
    route.fulfill({
      contentType: "text/javascript",
      body:
        "try { new Function('return 41 + 1')(); window.__lpEval = 'ran'; }" +
        " catch (error) { window.__lpEval = error.name; }",
    }),
  );
  await page.evaluate(
    () =>
      new Promise<void>((resolve, reject) => {
        const script = document.createElement("script");
        script.src = "/__csp-eval-probe.js";
        script.onload = () => resolve();
        script.onerror = () => reject(new Error("probe script did not load"));
        document.head.append(script);
      }),
  );
  expect(await page.evaluate(() => (window as { __lpEval?: string }).__lpEval)).toBe("ran");

  await expect.poll(() => violations).toContain("script-src:eval:report");
  expect(violations.some((v) => v.startsWith("img-src:") && v.endsWith(":report"))).toBe(true);
  expect(violations.some((v) => v.endsWith(":enforce"))).toBe(false);
});

test("the app works without CSP reports in rollback mode", async ({ page }) => {
  const violations = await collectViolations(page);
  for (const path of ["/bn", "/en/login", "/en/forgot-password", "/bn/no-such-page"]) {
    await page.goto(path);
    await page.waitForLoadState("networkidle");
  }
  expect(violations).toEqual([]);
});
