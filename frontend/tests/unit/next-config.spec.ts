import { expect, test } from "@playwright/test";
import {
  PHASE_DEVELOPMENT_SERVER,
  PHASE_PRODUCTION_BUILD,
  PHASE_PRODUCTION_SERVER,
} from "next/constants";

import nextConfig from "../../next.config";
import { InvalidApiBaseUrlError, InvalidCspModeError } from "@/config/security-headers";

/**
 * The real Next.js configuration wiring (S2.7 step 3; review finding L1 of step 2): the default export of
 * `next.config.ts` is called with a build phase and the environment, and the headers it produces are checked. The
 * phase alone decides `'unsafe-eval'` (never `NODE_ENV`); production builds enforce the full policy by default; the
 * development server stays Report-Only; `FRONTEND_CSP_MODE` is the strictly validated rollback switch.
 */

type Env = Record<string, string | undefined>;
const API = "http://localhost:15480";

async function headersFor(phase: string, env: Env): Promise<Map<string, string[]>> {
  const saved: Env = {};
  for (const name of Object.keys(env)) saved[name] = process.env[name];
  const target = process.env as Env;
  try {
    for (const [name, value] of Object.entries(env)) {
      if (value === undefined) delete target[name];
      else target[name] = value;
    }
    const config = nextConfig(phase);
    const rules = await config.headers!();
    expect(rules).toHaveLength(1);
    expect(rules[0]!.source).toBe("/:path*");
    const byName = new Map<string, string[]>();
    for (const { key, value } of rules[0]!.headers) {
      byName.set(key.toLowerCase(), [...(byName.get(key.toLowerCase()) ?? []), value]);
    }
    return byName;
  } finally {
    for (const [name, value] of Object.entries(saved)) {
      if (value === undefined) delete target[name];
      else target[name] = value;
    }
  }
}

const ENFORCED =
  "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; " +
  `img-src 'self'; font-src 'self'; connect-src 'self' ${API}; object-src 'none'; base-uri 'none'; ` +
  "form-action 'self'; frame-ancestors 'none'; manifest-src 'self'; worker-src 'none'";
const REPORT_ONLY =
  "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; " +
  `img-src 'self'; font-src 'self'; connect-src 'self' ${API}; object-src 'none'; base-uri 'none'; ` +
  "form-action 'self'; manifest-src 'self'; worker-src 'none'";

test.describe("next.config.ts default export (the real wiring)", () => {
  test("production build with NODE_ENV=development: enforced, no 'unsafe-eval' (L1)", async () => {
    const headers = await headersFor(PHASE_PRODUCTION_BUILD, {
      NODE_ENV: "development",
      NEXT_PUBLIC_API_BASE_URL: API,
      FRONTEND_CSP_MODE: undefined,
    });
    expect(headers.get("content-security-policy")).toEqual([ENFORCED]);
    expect(headers.has("content-security-policy-report-only")).toBe(false);
    expect([...headers.values()].flat().join("\n")).not.toContain("'unsafe-eval'");
    expect(headers.get("x-frame-options")).toEqual(["DENY"]);
    expect(headers.get("x-content-type-options")).toEqual(["nosniff"]);
    expect(headers.get("referrer-policy")).toEqual(["strict-origin-when-cross-origin"]);
  });

  test("production server phase: the same enforced headers", async () => {
    const headers = await headersFor(PHASE_PRODUCTION_SERVER, {
      NODE_ENV: "development",
      NEXT_PUBLIC_API_BASE_URL: API,
      FRONTEND_CSP_MODE: "enforce",
    });
    expect(headers.get("content-security-policy")).toEqual([ENFORCED]);
    expect(headers.has("content-security-policy-report-only")).toBe(false);
  });

  test("development server: Report-Only with 'unsafe-eval' there only, even with NODE_ENV=production (D-C)", async () => {
    for (const mode of [undefined, "enforce", "report-only"]) {
      const headers = await headersFor(PHASE_DEVELOPMENT_SERVER, {
        NODE_ENV: "production",
        NEXT_PUBLIC_API_BASE_URL: API,
        FRONTEND_CSP_MODE: mode,
      });
      expect(headers.get("content-security-policy")).toEqual(["frame-ancestors 'none'"]);
      expect(headers.get("content-security-policy-report-only")).toEqual([
        REPORT_ONLY.replace(
          "script-src 'self' 'unsafe-inline'",
          "script-src 'self' 'unsafe-inline' 'unsafe-eval'",
        ),
      ]);
    }
  });

  test("FRONTEND_CSP_MODE=report-only restores the accepted step 2 headers exactly (D-B)", async () => {
    const headers = await headersFor(PHASE_PRODUCTION_BUILD, {
      NODE_ENV: "production",
      NEXT_PUBLIC_API_BASE_URL: API,
      FRONTEND_CSP_MODE: "report-only",
    });
    expect(Object.fromEntries(headers)).toEqual({
      "content-security-policy": ["frame-ancestors 'none'"],
      "content-security-policy-report-only": [REPORT_ONLY],
      "x-frame-options": ["DENY"],
      "x-content-type-options": ["nosniff"],
      "referrer-policy": ["strict-origin-when-cross-origin"],
    });
  });

  test("an invalid FRONTEND_CSP_MODE stops the build (and the dev server)", async () => {
    for (const phase of [PHASE_PRODUCTION_BUILD, PHASE_DEVELOPMENT_SERVER]) {
      await expect(
        headersFor(phase, { NEXT_PUBLIC_API_BASE_URL: API, FRONTEND_CSP_MODE: "off" }),
      ).rejects.toBeInstanceOf(InvalidCspModeError);
    }
  });

  test("a configured but invalid API URL still stops the build", async () => {
    await expect(
      headersFor(PHASE_PRODUCTION_BUILD, {
        NEXT_PUBLIC_API_BASE_URL: "https://a;b.example.test",
        FRONTEND_CSP_MODE: undefined,
      }),
    ).rejects.toBeInstanceOf(InvalidApiBaseUrlError);
  });

  test("the unchanged rendering settings (static rendering, cacheComponents)", () => {
    const config = nextConfig(PHASE_PRODUCTION_BUILD);
    expect(config.cacheComponents).toBe(true);
    expect(config.partialPrefetching).toBe(true);
    expect(config.poweredByHeader).toBe(false);
  });
});
