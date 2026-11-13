import { expect, test } from "@playwright/test";
import {
  PHASE_DEVELOPMENT_SERVER,
  PHASE_PRODUCTION_BUILD,
  PHASE_PRODUCTION_SERVER,
} from "next/constants";

import {
  apiOriginOf,
  buildContentSecurityPolicy,
  cspDeliveryFrom,
  cspModeForPhase,
  DEVELOPMENT_SERVER_PHASE,
  FRAME_ANCESTORS_POLICY,
  InvalidApiBaseUrlError,
  InvalidCspModeError,
  securityHeaders,
} from "@/config/security-headers";

/**
 * S2.7 step 2 and its review corrections: the frontend security headers and the Content Security Policy builder
 * (`src/config/security-headers.ts`, used by `next.config.ts`). Owner decisions D1 (option B: no nonce,
 * `'unsafe-inline'` scripts), D2 (inline styles), D3 (no report endpoint); review corrections M1 (no
 * `upgrade-insecure-requests`), L1 (strict API URL, configured-but-invalid fails the build), L2 (mode by build
 * phase), L3 (literal policies), `base-uri 'none'`.
 */

const directives = (policy: string) =>
  new Map(
    policy.split("; ").map((part) => {
      const [name, ...values] = part.split(" ");
      return [name!, values] as const;
    }),
  );

test.describe("API origin for connect-src", () => {
  for (const [input, expected] of [
    ["http://localhost:15480", "http://localhost:15480"],
    ["http://localhost:15480/", "http://localhost:15480"],
    ["https://learn.example.test/api/v1", "https://learn.example.test"], // path dropped
    ["https://learn.example.test:443", "https://learn.example.test"], // default port dropped
    ["https://api.example.test:8443/x", "https://api.example.test:8443"],
    ["HTTPS://LEARN.EXAMPLE.TEST", "https://learn.example.test"],
    ["http://127.0.0.1:5080", "http://127.0.0.1:5080"],
    ["http://[::1]:5080/", "http://[::1]:5080"],
    ["https://bücher.example.test", "https://xn--bcher-kva.example.test"], // IDNA
  ] as const) {
    test(`${input} → ${expected}`, () => {
      expect(apiOriginOf(input)).toBe(expected);
    });
  }

  for (const input of [undefined, null, ""]) {
    test(`unset (${JSON.stringify(input)}) → 'self' only, no error`, () => {
      expect(apiOriginOf(input)).toBeNull();
    });
  }

  // Configured but invalid: the build must fail (review L1), never a silent 'self' or injected CSP syntax.
  for (const [name, input] of [
    ["not a URL", "not a url"],
    ["a relative path", "/api"],
    ["another scheme", "ftp://files.example.test"],
    ["javascript:", "javascript:alert(1)"],
    ["a directive separator", "https://a;b.example.test"],
    ["an encoded separator", "https://api.example.test%3Bscript-src"],
    ["a wildcard", "https://*.example.test"],
    ["a comma", "https://api.example.test,evil.test"],
    ["a single quote", "https://api.example.test'"],
    ["a double quote", 'https://api.example.test"'],
    ["a space", "https://api.example.test /"],
    ["credentials", "https://user:pw@api.example.test"],
    ["a query", "https://api.example.test/?x=1"],
    ["a fragment", "https://api.example.test/#x"],
    ["a leading space", " https://api.example.test"],
    ["an underscore host", "https://api_example.test"],
    ["a control character", "https://api.example.test\u0000"],
  ] as const) {
    test(`${name} fails the build`, () => {
      expect(() => apiOriginOf(input)).toThrow(InvalidApiBaseUrlError);
      expect(() => securityHeaders({ apiBaseUrl: input, mode: "production" })).toThrow(
        InvalidApiBaseUrlError,
      );
    });
  }
});

test.describe("Content Security Policy", () => {
  test("the Report-Only policy, literally (production build)", () => {
    expect(
      buildContentSecurityPolicy({
        apiBaseUrl: "http://localhost:15480",
        mode: "production",
        reportOnly: true,
      }),
    ).toBe(
      "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; " +
        "img-src 'self'; font-src 'self'; connect-src 'self' http://localhost:15480; object-src 'none'; " +
        "base-uri 'none'; form-action 'self'; manifest-src 'self'; worker-src 'none'",
    );
  });

  test("the enforced form for the later step, literally: adds only frame-ancestors", () => {
    expect(
      buildContentSecurityPolicy({
        apiBaseUrl: "https://learn.example.test",
        mode: "production",
        reportOnly: false,
      }),
    ).toBe(
      "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; " +
        "img-src 'self'; font-src 'self'; connect-src 'self' https://learn.example.test; object-src 'none'; " +
        "base-uri 'none'; form-action 'self'; frame-ancestors 'none'; manifest-src 'self'; worker-src 'none'",
    );
  });

  test("no upgrade-insecure-requests in any form (review M1)", () => {
    for (const mode of ["production", "development"] as const) {
      for (const reportOnly of [true, false]) {
        expect(
          buildContentSecurityPolicy({ apiBaseUrl: "https://a.example.test", mode, reportOnly }),
        ).not.toContain("upgrade-insecure-requests");
      }
    }
  });

  test("connect-src is the environment's API origin, or 'self' only when unset", () => {
    const connect = (apiBaseUrl: string | undefined) =>
      directives(
        buildContentSecurityPolicy({ apiBaseUrl, mode: "production", reportOnly: true }),
      ).get("connect-src");
    expect(connect("http://localhost:15480")).toEqual(["'self'", "http://localhost:15480"]);
    expect(connect("https://learn.example.test/api")).toEqual([
      "'self'",
      "https://learn.example.test",
    ]);
    expect(connect(undefined)).toEqual(["'self'"]);
  });

  test("development only adds 'unsafe-eval'", () => {
    const dev = directives(
      buildContentSecurityPolicy({
        apiBaseUrl: "http://localhost:5080",
        mode: "development",
        reportOnly: true,
      }),
    );
    const prod = directives(
      buildContentSecurityPolicy({
        apiBaseUrl: "http://localhost:5080",
        mode: "production",
        reportOnly: true,
      }),
    );
    expect(dev.get("script-src")).toEqual(["'self'", "'unsafe-inline'", "'unsafe-eval'"]);
    expect(prod.get("script-src")).toEqual(["'self'", "'unsafe-inline'"]);
    expect([...dev.keys()]).toEqual([...prod.keys()]);
  });

  test("never a wildcard, a data: or blob: source, a nonce, or a report endpoint", () => {
    for (const mode of ["production", "development"] as const) {
      for (const reportOnly of [true, false]) {
        const policy = buildContentSecurityPolicy({
          apiBaseUrl: "https://a.example.test",
          mode,
          reportOnly,
        });
        expect(policy).not.toMatch(/\*|data:|blob:|nonce-|report-uri|report-to|strict-dynamic/);
        const names = policy.split("; ").map((part) => part.split(" ")[0]);
        expect(new Set(names).size).toBe(names.length); // each directive once
      }
    }
  });
});

test.describe("CSP mode by Next.js build phase (review L2)", () => {
  test("only the development server is development", () => {
    expect(DEVELOPMENT_SERVER_PHASE).toBe(PHASE_DEVELOPMENT_SERVER);
    expect(cspModeForPhase(PHASE_DEVELOPMENT_SERVER)).toBe("development");
    expect(cspModeForPhase(PHASE_PRODUCTION_BUILD)).toBe("production");
    expect(cspModeForPhase(PHASE_PRODUCTION_SERVER)).toBe("production");
    expect(cspModeForPhase("anything else")).toBe("production");
  });

  test("NODE_ENV cannot add 'unsafe-eval' to a build", () => {
    const original = process.env.NODE_ENV;
    (process.env as Record<string, string | undefined>).NODE_ENV = "development";
    try {
      const policy = securityHeaders({
        apiBaseUrl: "https://a.example.test",
        mode: cspModeForPhase(PHASE_PRODUCTION_BUILD),
      }).find((header) => header.key === "Content-Security-Policy")!.value;
      expect(policy).not.toContain("'unsafe-eval'");
    } finally {
      (process.env as Record<string, string | undefined>).NODE_ENV = original;
    }
  });
});

const FULL_POLICY = (connect: string, reportOnly: boolean) =>
  "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; " +
  `img-src 'self'; font-src 'self'; connect-src ${connect}; object-src 'none'; ` +
  `base-uri 'none'; form-action 'self'; ${reportOnly ? "" : "frame-ancestors 'none'; "}` +
  "manifest-src 'self'; worker-src 'none'";
const OTHER_HEADERS = [
  { key: "X-Frame-Options", value: "DENY" },
  { key: "X-Content-Type-Options", value: "nosniff" },
  { key: "Referrer-Policy", value: "strict-origin-when-cross-origin" },
];

test.describe("frontend security headers (S2.7 step 3)", () => {
  test("production default: ONE enforced CSP with the full policy, no Report-Only (D-A)", () => {
    for (const delivery of [undefined, "enforce"] as const) {
      const headers = securityHeaders({
        apiBaseUrl: "http://localhost:15480",
        mode: "production",
        delivery,
      });
      expect(headers).toEqual([
        {
          key: "Content-Security-Policy",
          value: FULL_POLICY("'self' http://localhost:15480", false),
        },
        ...OTHER_HEADERS,
      ]);
      const names = headers.map((header) => header.key.toLowerCase());
      expect(new Set(names).size).toBe(names.length);
      expect(names).not.toContain("content-security-policy-report-only");
    }
  });

  test("the enforced policy is literal, includes frame-ancestors and never unsafe-eval or upgrades", () => {
    const value = securityHeaders({
      apiBaseUrl: "https://learn.example.test",
      mode: "production",
    })[0]!.value;
    expect(value).toBe(
      "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; " +
        "img-src 'self'; font-src 'self'; connect-src 'self' https://learn.example.test; object-src 'none'; " +
        "base-uri 'none'; form-action 'self'; frame-ancestors 'none'; manifest-src 'self'; worker-src 'none'",
    );
    expect(value).not.toMatch(/unsafe-eval|upgrade-insecure-requests|nonce-|\*|data:/);
  });

  test("rollback (report-only): exactly the accepted step 2 headers (D-B)", () => {
    expect(
      securityHeaders({
        apiBaseUrl: "http://localhost:15480",
        mode: "production",
        delivery: "report-only",
      }),
    ).toEqual([
      { key: "Content-Security-Policy", value: FRAME_ANCESTORS_POLICY },
      {
        key: "Content-Security-Policy-Report-Only",
        value:
          "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; " +
          "img-src 'self'; font-src 'self'; connect-src 'self' http://localhost:15480; object-src 'none'; " +
          "base-uri 'none'; form-action 'self'; manifest-src 'self'; worker-src 'none'",
      },
      ...OTHER_HEADERS,
    ]);
    expect(FRAME_ANCESTORS_POLICY).toBe("frame-ancestors 'none'");
  });

  test("the development server stays Report-Only even when enforcement is requested (D-C)", () => {
    for (const delivery of [undefined, "enforce", "report-only"] as const) {
      expect(
        securityHeaders({ apiBaseUrl: "http://localhost:5080", mode: "development", delivery }),
      ).toEqual([
        { key: "Content-Security-Policy", value: FRAME_ANCESTORS_POLICY },
        {
          key: "Content-Security-Policy-Report-Only",
          value: FULL_POLICY("'self' http://localhost:5080", true).replace(
            "script-src 'self' 'unsafe-inline'",
            "script-src 'self' 'unsafe-inline' 'unsafe-eval'",
          ),
        },
        ...OTHER_HEADERS,
      ]);
    }
  });
});

test.describe("FRONTEND_CSP_MODE (rollback switch, D-B)", () => {
  test("unset or empty enforces; enforce and report-only exactly", () => {
    expect(cspDeliveryFrom(undefined)).toBe("enforce");
    expect(cspDeliveryFrom(null)).toBe("enforce");
    expect(cspDeliveryFrom("")).toBe("enforce");
    expect(cspDeliveryFrom("enforce")).toBe("enforce");
    expect(cspDeliveryFrom("report-only")).toBe("report-only");
  });

  for (const value of [
    "Enforce",
    "REPORT-ONLY",
    "report_only",
    "reportonly",
    " report-only",
    "report-only ",
    "off",
    "none",
    "false",
    "0",
    "enforce;script-src *",
  ]) {
    test(`${JSON.stringify(value)} fails the build with a safe diagnostic`, () => {
      let error: unknown;
      try {
        cspDeliveryFrom(value);
      } catch (caught) {
        error = caught;
      }
      expect(error).toBeInstanceOf(InvalidCspModeError);
      const message = (error as Error).message;
      expect(message).toContain("FRONTEND_CSP_MODE");
      // The input itself is never echoed (only the variable and the allowed values are named).
      expect(message).not.toContain(JSON.stringify(value));
    });
  }
});
