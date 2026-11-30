import { expect, test } from "@playwright/test";

import {
  accounts,
  assertConnectSrcAllows,
  authenticatedTarget,
  disposableApiOrigin,
  type GuardEnvironment,
  type ResolvedApiTargets,
} from "../e2e/integration/support/real-api";

/**
 * The disposable-target guard shared by every authenticated real-API spec (`accounts()` and `assertDisposableTarget` in
 * `tests/e2e/integration/support/real-api.ts`). The pure checks are exercised directly, and `accounts()` itself with a
 * target the preliminary checks refuse (so the Next.js environment is never resolved and no `.env*` file is read). No
 * API, database, build or account file is touched, and the account values below are placeholders, never real
 * credentials.
 */

const DISPOSABLE = "http://localhost:15580";
const valid: GuardEnvironment = {
  LP_IT_ACCOUNTS: "accounts.json",
  LP_IT_DISPOSABLE: "1",
  NEXT_PUBLIC_API_BASE_URL: `${DISPOSABLE}/`,
};
const resolvedTo = (publicApiBaseUrl?: string, internalApiUrl?: string): ResolvedApiTargets => ({
  publicApiBaseUrl,
  internalApiUrl,
});
const refusal = /The authenticated real-API tests refuse to run/;

test.describe("disposableApiOrigin", () => {
  test("a disposable API origin is accepted and returned as an origin", () => {
    expect(disposableApiOrigin(valid, resolvedTo(DISPOSABLE))).toBe(DISPOSABLE);
    expect(disposableApiOrigin(valid, resolvedTo(DISPOSABLE, `${DISPOSABLE}/internal`))).toBe(
      DISPOSABLE,
    );
  });

  for (const flag of [undefined, "", "0", "true", "yes", " 1"]) {
    test(`LP_IT_DISPOSABLE=${JSON.stringify(flag)} is refused`, () => {
      expect(() =>
        disposableApiOrigin({ ...valid, LP_IT_DISPOSABLE: flag }, resolvedTo(DISPOSABLE)),
      ).toThrow(/LP_IT_DISPOSABLE must be exactly 1/);
    });
  }

  for (const url of [
    undefined,
    "",
    "/api",
    "localhost:15580",
    "ftp://localhost:15580",
    "not a url",
  ]) {
    test(`NEXT_PUBLIC_API_BASE_URL=${JSON.stringify(url)} is refused (not explicit or not absolute http(s))`, () => {
      expect(() =>
        disposableApiOrigin({ ...valid, NEXT_PUBLIC_API_BASE_URL: url }, resolvedTo(DISPOSABLE)),
      ).toThrow(/NEXT_PUBLIC_API_BASE_URL must be set explicitly/);
    });
  }

  for (const url of [
    "http://localhost:15080",
    "https://localhost:15443",
    "http://127.0.0.1:15080",
    "http://[::1]:15080",
    "http://[::ffff:127.0.0.1]:15080",
    "http://localhost.:15080",
    "http://dev-machine:15443",
  ]) {
    test(`the Development API port is refused on any hostname: ${url}`, () => {
      expect(() =>
        disposableApiOrigin({ ...valid, NEXT_PUBLIC_API_BASE_URL: url }, resolvedTo(url)),
      ).toThrow(/is the Development API/);
    });
  }

  test("a build that would resolve another public API origin is refused", () => {
    expect(() => disposableApiOrigin(valid, resolvedTo("http://localhost:15080"))).toThrow(
      /would resolve NEXT_PUBLIC_API_BASE_URL to another origin/,
    );
    expect(() => disposableApiOrigin(valid, resolvedTo(undefined))).toThrow(refusal);
  });

  for (const internal of [
    "http://localhost:15080",
    "http://localhost:15581",
    "",
    "relative/path",
  ]) {
    test(`API_INTERNAL_URL=${JSON.stringify(internal)} (another origin or not absolute) is refused`, () => {
      expect(() => disposableApiOrigin(valid, resolvedTo(DISPOSABLE, internal))).toThrow(
        /API_INTERNAL_URL/,
      );
    });
  }
});

test.describe("validation order (finding L1)", () => {
  test("the flag and URL checks run first: the Next.js environment is not resolved when they refuse", () => {
    let resolved = 0;
    const resolve = () => {
      resolved++;
      return resolvedTo(DISPOSABLE);
    };
    for (const env of [
      { ...valid, LP_IT_DISPOSABLE: undefined },
      { ...valid, NEXT_PUBLIC_API_BASE_URL: undefined },
      { ...valid, NEXT_PUBLIC_API_BASE_URL: "http://localhost:15080" },
    ]) {
      expect(() => disposableApiOrigin(env, resolve)).toThrow(refusal);
      expect(() => authenticatedTarget(env, resolve)).toThrow(refusal);
    }
    expect(resolved).toBe(0);

    // Once they pass, the targets are resolved exactly once per check.
    expect(disposableApiOrigin(valid, resolve)).toBe(DISPOSABLE);
    expect(resolved).toBe(1);
  });
});

test.describe("accounts() (finding L3: the wiring every authenticated spec relies on)", () => {
  test("with LP_IT_ACCOUNTS set and the Development API as the target, it throws before anything can sign in or write", () => {
    const names = ["LP_IT_ACCOUNTS", "LP_IT_DISPOSABLE", "NEXT_PUBLIC_API_BASE_URL"] as const;
    const saved = Object.fromEntries(names.map((name) => [name, process.env[name]]));
    const target = process.env as Record<string, string | undefined>;
    const cases: { env: Record<(typeof names)[number], string | undefined>; refusal: RegExp }[] = [
      {
        env: {
          LP_IT_ACCOUNTS: "placeholder-accounts.json", // never read: the guard throws first
          LP_IT_DISPOSABLE: "1",
          NEXT_PUBLIC_API_BASE_URL: "http://localhost:15080",
        },
        refusal: /is the Development API/,
      },
      {
        env: {
          LP_IT_ACCOUNTS: "placeholder-accounts.json",
          LP_IT_DISPOSABLE: undefined,
          NEXT_PUBLIC_API_BASE_URL: "http://localhost:15080",
        },
        refusal: /LP_IT_DISPOSABLE must be exactly 1/,
      },
    ];
    try {
      for (const { env, refusal: expected } of cases) {
        for (const name of names) {
          if (env[name] === undefined) delete target[name];
          else target[name] = env[name];
        }
        let signedIn = false;
        const authenticatedTest = () => {
          accounts();
          signedIn = true; // stands for the test's first sign-in or write
        };
        // A refusal, not a skip (a skip would not match) and not a missing account file (the file is never read).
        expect(authenticatedTest).toThrow(expected);
        expect(signedIn).toBe(false);
      }
    } finally {
      for (const name of names) {
        if (saved[name] === undefined) delete target[name];
        else target[name] = saved[name];
      }
    }
  });
});

test.describe("authenticatedTarget", () => {
  test("without LP_IT_ACCOUNTS the test is skipped and nothing is checked or resolved (anonymous runs unaffected)", () => {
    let resolved = 0;
    const resolve = () => {
      resolved++;
      return resolvedTo("http://localhost:15080");
    };
    // Even a Development API target and no disposable flag pass: anonymous-only runs never sign in or write.
    for (const env of [
      {},
      { NEXT_PUBLIC_API_BASE_URL: "http://localhost:15080" },
      { LP_IT_ACCOUNTS: "", LP_IT_DISPOSABLE: "0" },
    ] satisfies GuardEnvironment[]) {
      expect(authenticatedTarget(env, resolve)).toEqual({ skip: true });
    }
    expect(resolved).toBe(0);
  });

  test("with LP_IT_ACCOUNTS a disposable target passes with its origin", () => {
    expect(authenticatedTarget(valid, () => resolvedTo(DISPOSABLE))).toEqual({
      skip: false,
      api: DISPOSABLE,
    });
  });

  test("with LP_IT_ACCOUNTS anything else fails closed (it throws; it is never skipped)", () => {
    expect(() =>
      authenticatedTarget({ ...valid, LP_IT_DISPOSABLE: undefined }, () => resolvedTo(DISPOSABLE)),
    ).toThrow(/LP_IT_DISPOSABLE/);
    expect(() =>
      authenticatedTarget({ ...valid, NEXT_PUBLIC_API_BASE_URL: undefined }, () =>
        resolvedTo(DISPOSABLE),
      ),
    ).toThrow(/NEXT_PUBLIC_API_BASE_URL/);
    expect(() =>
      authenticatedTarget({ ...valid, NEXT_PUBLIC_API_BASE_URL: "http://localhost:15080" }, () =>
        resolvedTo("http://localhost:15080"),
      ),
    ).toThrow(/Development API/);
    expect(() =>
      authenticatedTarget(valid, () => resolvedTo(DISPOSABLE, "http://localhost:15080")),
    ).toThrow(/API_INTERNAL_URL/);
  });
});

test.describe("assertConnectSrcAllows", () => {
  const csp = (connect: string) =>
    `default-src 'self'; connect-src ${connect}; object-src 'none'; frame-ancestors 'none'`;

  test("a frontend that talks to the disposable API only is accepted", () => {
    expect(() => assertConnectSrcAllows(csp(`'self' ${DISPOSABLE}`), DISPOSABLE)).not.toThrow();
  });

  test("no enforced policy, another API, or a Development API origin is refused", () => {
    expect(() => assertConnectSrcAllows(undefined, DISPOSABLE)).toThrow(
      /no enforced Content-Security-Policy/,
    );
    expect(() => assertConnectSrcAllows(csp("'self' http://localhost:15080"), DISPOSABLE)).toThrow(
      /does not talk to/,
    );
    expect(() =>
      assertConnectSrcAllows(csp(`'self' ${DISPOSABLE} http://localhost:15080`), DISPOSABLE),
    ).toThrow(/allows the Development API/);
    expect(() => assertConnectSrcAllows("default-src 'self'", DISPOSABLE)).toThrow(
      /does not talk to/,
    );
  });
});
