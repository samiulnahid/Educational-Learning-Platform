import { readFileSync, writeFileSync } from "node:fs";
import { dirname } from "node:path";

import * as nextEnv from "@next/env";
import {
  expect,
  test,
  type APIRequestContext,
  type APIResponse,
  type Page,
} from "@playwright/test";

import { catalogs } from "../../support/i18n";
import { totpAt } from "../../support/totp";

/**
 * Support for the authenticated REAL-API integration specs (S2.8 step 2). They run only against DISPOSABLE test
 * infrastructure: a throwaway database with fake accounts, never a real or shared database and never real people.
 * `accounts()` enforces it for every authenticated spec: with `LP_IT_ACCOUNTS` set, it refuses (before any sign-in or
 * write) unless `LP_IT_DISPOSABLE=1` and `NEXT_PUBLIC_API_BASE_URL` is an explicit, non-Development API origin that
 * the frontend build also resolves (see `disposableApiOrigin`).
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

// ---- Safety guard: the disposable target (shared by every authenticated spec) ------------------------------------

/**
 * The Development API's ports (`launchSettings.json`: the http profile on 15080, the https profile on 15443). They
 * are refused on EVERY hostname, so no spelling of the host (a trailing dot, an IPv4-mapped IPv6 loopback, the
 * machine name, another alias) can reach the Development API through an authenticated spec.
 */
const DEVELOPMENT_API_PORTS = new Set(["15080", "15443"]);

/** An absolute http(s) origin, or `undefined` for anything else (missing, relative, another scheme, unparsable). */
export function originOf(value: string | undefined): string | undefined {
  if (!value) return undefined;
  try {
    const url = new URL(value);
    return url.protocol === "http:" || url.protocol === "https:" ? url.origin : undefined;
  } catch {
    return undefined;
  }
}

/** Whether an origin (as returned by `originOf`) uses a Development API port, whatever its hostname or scheme. */
export function isDevelopmentApi(origin: string): boolean {
  return DEVELOPMENT_API_PORTS.has(new URL(origin).port);
}

function refuse(reason: string): never {
  throw new Error(`The authenticated real-API tests refuse to run: ${reason}`);
}

/** The two API addresses of the frontend under test, as Next.js resolves them for its production build and server. */
export type ResolvedApiTargets = {
  publicApiBaseUrl: string | undefined;
  internalApiUrl: string | undefined;
};

/** The environment variables the guard reads (a subset of `process.env`). */
export type GuardEnvironment = {
  LP_IT_ACCOUNTS?: string;
  LP_IT_DISPOSABLE?: string;
  NEXT_PUBLIC_API_BASE_URL?: string;
};

/** The guard's variables, read from the process environment at the time of the call. */
function guardEnvironment(): GuardEnvironment {
  return {
    LP_IT_ACCOUNTS: process.env.LP_IT_ACCOUNTS,
    LP_IT_DISPOSABLE: process.env.LP_IT_DISPOSABLE,
    NEXT_PUBLIC_API_BASE_URL: process.env.NEXT_PUBLIC_API_BASE_URL,
  };
}

/**
 * The checks on the environment. Returns the disposable API origin or throws, in this order:
 * 1. `LP_IT_DISPOSABLE` is exactly `1`.
 * 2. `NEXT_PUBLIC_API_BASE_URL` is set in the process environment (never taken from `.env.local`), is an absolute
 *    http(s) URL, and does not use a Development API port (15080 or 15443) on any hostname.
 * 3. As Next.js resolves the environment, `NEXT_PUBLIC_API_BASE_URL` is that same origin and `API_INTERNAL_URL` (the
 *    server-side API address) is unset or the same origin.
 *
 * `resolved` may be the targets themselves or a function that resolves them (`nextEnvironment`, which reads the
 * frontend's `.env*` files). A function is called only after checks 1 and 2 have passed, so a run refused by them
 * never resolves the Next.js environment or reads any `.env*` file.
 */
export function disposableApiOrigin(
  env: GuardEnvironment,
  resolved: ResolvedApiTargets | (() => ResolvedApiTargets),
): string {
  if (env.LP_IT_DISPOSABLE !== "1") {
    refuse(
      "LP_IT_DISPOSABLE must be exactly 1 (they sign in with the fake accounts and write to the database).",
    );
  }
  const api = originOf(env.NEXT_PUBLIC_API_BASE_URL);
  if (!api)
    refuse(
      "NEXT_PUBLIC_API_BASE_URL must be set explicitly to the disposable API's absolute http(s) URL.",
    );
  if (isDevelopmentApi(api)) refuse(`${api} is the Development API.`);

  // Only now: resolving the Next.js environment reads the frontend's `.env*` files.
  const targets = typeof resolved === "function" ? resolved() : resolved;
  if (originOf(targets.publicApiBaseUrl) !== api) {
    refuse("the frontend build would resolve NEXT_PUBLIC_API_BASE_URL to another origin.");
  }
  if (targets.internalApiUrl !== undefined && originOf(targets.internalApiUrl) !== api) {
    refuse(
      "API_INTERNAL_URL (the frontend server's API address, from the environment or a frontend/.env* file) is " +
        "set to another origin or is not an absolute http(s) URL.",
    );
  }
  return api;
}

/**
 * The check on the frontend under test, with no I/O: its enforced CSP `connect-src` (compiled into the build from the
 * API origin the browser bundle uses) contains `api` and no Development API origin.
 */
export function assertConnectSrcAllows(csp: string | undefined, api: string): void {
  if (!csp)
    refuse(
      "the frontend under test sends no enforced Content-Security-Policy to read its API origin from.",
    );
  const connect = csp
    .split(";")
    .map((directive) => directive.trim().split(/\s+/))
    .find(([name]) => name === "connect-src");
  const sources = (connect ?? [])
    .slice(1)
    .map((source) => originOf(source))
    .filter((origin) => origin !== undefined);
  if (!sources.includes(api))
    refuse(`the frontend under test does not talk to ${api} (connect-src: ${connect?.join(" ")}).`);
  if (sources.some(isDevelopmentApi)) refuse("the frontend under test allows the Development API.");
}

/**
 * Decides how an authenticated test starts. Without `LP_IT_ACCOUNTS` it is skipped and nothing is checked (nothing
 * can sign in, so nothing can be written; `resolve` is not even called), which keeps anonymous-only runs working
 * against any API. With it, only a disposable target passes (`disposableApiOrigin`, which calls `resolve` only after
 * the flag and URL checks); anything else throws before the first sign-in or write.
 */
export function authenticatedTarget(
  env: GuardEnvironment,
  resolve: () => ResolvedApiTargets,
): { skip: true } | { skip: false; api: string } {
  if (!env.LP_IT_ACCOUNTS) return { skip: true };
  return { skip: false, api: disposableApiOrigin(env, resolve) };
}

/**
 * The API addresses Next.js gives the build and the server under test, resolved exactly as `next build` and
 * `next start` do (installed `@next/env` 16.4.6), read without leaving any change in this process.
 *
 * Mode (L4, verified in the installed code): `next build` and `next start` both call `loadEnvConfig(dir, false)`,
 * and `@next/env` picks the files from `NODE_ENV === "test" ? "test" : dev ? "development" : "production"`. The Next
 * CLI only defaults `NODE_ENV` (`NODE_ENV ||= "production"`), Playwright never sets it, and the web server and this
 * worker inherit the same value from the runner. So calling it here with `dev = false` reads the same files as the
 * build (`.env.production.local`, `.env.local`, `.env.production`, `.env`, or the `test` set when `NODE_ENV=test`).
 *
 * Precedence (H1): `loadEnvConfig` returns `combinedEnv` as the live `process.env` object, which is restored below,
 * so it is not used. `parsedEnv` is a separate object holding exactly the file-derived values: for each key not in the
 * initial process environment, the value of the first file that defines it. A key in the process environment always
 * wins (an empty value included), as it does for Next.js.
 */
function nextEnvironment(): ResolvedApiTargets {
  // The frontend directory is the directory of the Playwright configuration file (playwright.api.config.ts).
  const configFile = test.info().config.configFile;
  if (!configFile)
    refuse("the Playwright configuration file (and so the frontend directory) is unknown.");
  const frontendDir = dirname(configFile);

  const before: Record<string, string | undefined> = { ...process.env };
  let fromFiles: Record<string, string | undefined>;
  try {
    const { parsedEnv } = nextEnv.loadEnvConfig(
      frontendDir,
      false,
      { info: () => {}, error: () => {} },
      true,
    );
    fromFiles = { ...(parsedEnv ?? {}) };
  } finally {
    // Exact restoration: keys the call added are removed, keys it removed or changed get their old values back.
    for (const key of Object.keys(process.env)) if (!(key in before)) delete process.env[key];
    for (const [key, value] of Object.entries(before))
      if (value !== undefined) process.env[key] = value;
  }

  // `@next/env` treats the environment it first saw in this process as "the process environment". If that differs
  // from the current one for the two keys checked here, its file precedence would not match the build: refuse.
  for (const key of ["NEXT_PUBLIC_API_BASE_URL", "API_INTERNAL_URL"]) {
    // Read through the namespace: `initialEnv` is a live export, set by the call above.
    if (nextEnv.initialEnv?.[key] !== before[key]) {
      refuse(`${key} changed in this process after @next/env first read the environment.`);
    }
  }
  const resolve = (key: string) => (key in before ? before[key] : fromFiles[key]);
  return {
    publicApiBaseUrl: resolve("NEXT_PUBLIC_API_BASE_URL"),
    internalApiUrl: resolve("API_INTERNAL_URL"),
  };
}

/**
 * The full guard, for a spec's `beforeAll`: the environment checks (`disposableApiOrigin`) and then the frontend under
 * test (`assertConnectSrcAllows`), read from its public login page only. Returns the API origin. Throws before any
 * sign-in or write.
 */
export async function assertDisposableTarget(
  request: APIRequestContext,
  baseURL: string,
): Promise<string> {
  const api = disposableApiOrigin(guardEnvironment(), nextEnvironment);
  const page = await request.get(new URL("/en/login", baseURL).href);
  assertConnectSrcAllows(page.headers()["content-security-policy"], api);
  return api;
}

/**
 * The fake accounts, or skips the calling test when no disposable account file is configured. With an account file,
 * the target must be disposable (`authenticatedTarget`): otherwise this throws before the test's first sign-in or
 * write, so every authenticated spec fails closed. Every authenticated test calls this before it signs in or writes.
 */
export function accounts(): Accounts {
  const target = authenticatedTarget(guardEnvironment(), nextEnvironment);
  test.skip(
    target.skip,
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
