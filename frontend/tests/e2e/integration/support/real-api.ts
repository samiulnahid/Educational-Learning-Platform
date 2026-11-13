import { readFileSync, writeFileSync } from "node:fs";

import { expect, test, type APIResponse, type Page } from "@playwright/test";

import { catalogs } from "../../support/i18n";
import { totpAt } from "../../support/totp";

/**
 * Support for the authenticated REAL-API integration specs (S2.8 step 2). They run only against DISPOSABLE test
 * infrastructure: a throwaway database with fake accounts, never a real or shared database and never real people.
 *
 * - `NEXT_PUBLIC_API_BASE_URL`: the real API (the build under test talks to it; also the CSP `connect-src` origin).
 * - `LP_IT_ACCOUNTS`: path to a JSON file with the fake accounts of that disposable database:
 *   `{ superAdmin: { email, password, totpSecret, recoveryCodes, lastTotpStep }, academicAdmin, student, marketing:
 *   { email, password } }`. Without it the authenticated specs are skipped (the anonymous checks still run).
 *
 * The real API's protections stay on: rate limits (few sign-ins, one worker), TOTP replay protection (each time step
 * used once, also across runs, via `lastTotpStep` in the accounts file) and lockout (at most one wrong code per run).
 */

export type Account = { email: string; password: string };
export type Accounts = {
  superAdmin: Account & { totpSecret: string; recoveryCodes: string[]; lastTotpStep: number };
  academicAdmin: Account;
  student: Account;
  marketing: Account;
};

const ACCOUNTS_FILE = process.env.LP_IT_ACCOUNTS;

export function apiBaseUrl(): string {
  const value = process.env.NEXT_PUBLIC_API_BASE_URL;
  if (!value) throw new Error("NEXT_PUBLIC_API_BASE_URL must point at the real API under test.");
  return new URL(value).origin;
}

/** The fake accounts, or skips the calling test when no disposable account file is configured. */
export function accounts(): Accounts {
  test.skip(
    !ACCOUNTS_FILE,
    "LP_IT_ACCOUNTS is not set: no disposable test accounts for the real API.",
  );
  return JSON.parse(readFileSync(ACCOUNTS_FILE!, "utf8")) as Accounts;
}

/** A TOTP code for the fake SuperAdmin whose time step was never used (the API refuses replays); waits if needed. */
export async function nextSuperAdminCode(): Promise<string> {
  for (;;) {
    const data = JSON.parse(readFileSync(ACCOUNTS_FILE!, "utf8")) as Accounts;
    const now = Math.floor(Date.now() / 30_000);
    const step = Math.max(now, data.superAdmin.lastTotpStep + 1);
    if (step <= now + 1) {
      data.superAdmin.lastTotpStep = step;
      writeFileSync(ACCOUNTS_FILE!, JSON.stringify(data, null, 2));
      return totpAt(data.superAdmin.totpSecret, step);
    }
    await new Promise((resolve) => setTimeout(resolve, 1_000));
  }
}

const en = catalogs.en;

/** Fills and submits the real login form (English). */
export async function submitLogin(page: Page, account: Account) {
  await page.goto("/en/login");
  const form = page.getByRole("form", { name: en.auth.login.formLabel });
  await form.getByLabel(en.auth.fields.email).fill(account.email);
  await form.getByLabel(en.auth.fields.password).fill(account.password);
  await form.getByRole("button", { name: en.auth.login.submit }).click();
}

/** Submits a TOTP code in the real second sign-in step. */
export async function submitTotp(page: Page, code: string) {
  const form = page.getByRole("form", { name: en.auth.twoFactor.formLabelCode });
  await form.getByLabel(en.auth.twoFactor.verify.codeLabel).fill(code);
  await form.getByRole("button", { name: en.auth.twoFactor.verify.submit }).click();
}

export type CspCollector = { violations: string[]; console: string[] };

/** Collects every CSP violation (any disposition) and CSP console message of a page, across navigations. */
export async function collectCsp(page: Page): Promise<CspCollector> {
  const collected: CspCollector = { violations: [], console: [] };
  await page.exposeBinding("__lpCspViolation", (_source, value: string) => {
    collected.violations.push(value);
  });
  await page.addInitScript(() => {
    document.addEventListener("securitypolicyviolation", (event) => {
      void (
        window as unknown as { __lpCspViolation: (value: string) => Promise<void> }
      ).__lpCspViolation(`${event.effectiveDirective}:${event.blockedURI}:${event.disposition}`);
    });
  });
  page.on("console", (message) => {
    if (/content.security.policy|report.only|refused to/i.test(message.text())) {
      collected.console.push(message.text());
    }
  });
  return collected;
}

export async function expectNoCspReports(page: Page, collected: CspCollector) {
  await page.waitForLoadState("networkidle").catch(() => undefined);
  await page.waitForTimeout(300);
  expect(collected.violations, "CSP violations").toEqual([]);
  expect(collected.console, "CSP console messages").toEqual([]);
}

/** Each named header exactly once with the exact value (`null`: must be absent). */
export function expectHeaders(
  response: APIResponse,
  label: string,
  expected: Record<string, string | null>,
) {
  const all = response.headersArray();
  for (const [name, value] of Object.entries(expected)) {
    const values = all.filter((h) => h.name.toLowerCase() === name).map((h) => h.value);
    expect(values, `${name} on ${label}`).toEqual(value === null ? [] : [value]);
  }
}

/** The enforced frontend policy of a production build talking to `apiOrigin` (S2.7 step 3). */
export const frontendCsp = (apiOrigin: string) =>
  "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; " +
  `img-src 'self'; font-src 'self'; connect-src 'self' ${apiOrigin}; object-src 'none'; ` +
  "base-uri 'none'; form-action 'self'; frame-ancestors 'none'; manifest-src 'self'; worker-src 'none'";

/** The API's security headers (S2.7 step 1), on every API response. */
export const API_HEADERS = {
  "content-security-policy":
    "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'",
  "x-frame-options": "DENY",
  "x-content-type-options": "nosniff",
  "referrer-policy": "strict-origin-when-cross-origin",
  "permissions-policy": "camera=(), microphone=(), geolocation=(), usb=()",
  "cross-origin-resource-policy": "same-site",
} as const;

export function expectApiHeaders(response: APIResponse, label: string) {
  expectHeaders(response, label, API_HEADERS);
  const cache = response.headersArray().filter((h) => h.name.toLowerCase() === "cache-control");
  expect(cache.length, `cache-control once on ${label}`).toBe(1);
  expect(cache[0]!.value, `no-store on ${label}`).toContain("no-store");
}
