import { expect, test } from "@playwright/test";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { MutationObserver, QueryClient } from "@tanstack/react-query";

import { QrCode } from "@/features/auth/components/two-factor/qr-code";
import {
  CHALLENGE_LIFETIME_MS,
  localTimeLeft,
  monotonicNow,
} from "@/features/auth/lib/challenge-timer";
import { SENSITIVE_MUTATION } from "@/features/auth/lib/sensitive-mutation";
import { type SubmitGuard, useSubmitGuard } from "@/features/auth/lib/submit-guard";
import { normalizeTotpCode } from "@/features/auth/schemas/two-factor";
import { isApiError } from "@/lib/api/errors";
import { parseSetup } from "@/services/two-factor";

/**
 * Regression tests for the S2.5c review corrections (M1, M2, L1, L5 and the QR safeguard) at the unit level. The
 * browser-level checks (focus, live regions, messages, pagehide, the real mutation cache) are in
 * tests/e2e/two-factor.spec.ts. Every secret here is a made-up test value.
 */

const SECRET = "JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP";
const EXPIRES = "2026-11-12T10:05:00Z";
const tick = () => new Promise((resolve) => setTimeout(resolve, 5));

test.describe("M1: TanStack Query keeps no sensitive mutation data (the actual lifecycle)", () => {
  const sensitive = "password-123";
  const run = async (observer: MutationObserver<string, Error, string>, value: string) =>
    observer.mutate(value).catch(() => undefined);

  test("without reset, a settled mutation stays in the cache while its observer is attached", async () => {
    const client = new QueryClient();
    const observer = new MutationObserver<string, Error, string>(client, {
      ...SENSITIVE_MUTATION,
      mutationFn: async (value) => `result-of-${value}`,
    });
    await run(observer, sensitive);
    await tick();
    // gcTime: 0 alone is not enough while mounted: this is why the components call reset().
    expect(
      client
        .getMutationCache()
        .getAll()
        .map((m) => m.state.variables),
    ).toEqual([sensitive]);
  });

  test("gcTime 0 + reset() (as in onSuccess / onError) removes variables and data", async () => {
    for (const fails of [false, true]) {
      const client = new QueryClient();
      let received: string | undefined;
      const observer: MutationObserver<string, Error, string> = new MutationObserver<
        string,
        Error,
        string
      >(client, {
        ...SENSITIVE_MUTATION,
        mutationFn: async (value) => {
          if (fails) throw new Error("rejected");
          return `secret-result-${value}`;
        },
        // Like the components: consume the value first, then reset inside the callback.
        onSuccess: (data) => {
          received = data;
          observer.reset();
        },
        onError: () => observer.reset(),
      });
      await run(observer, sensitive);
      await tick();
      if (!fails) expect(received).toBe(`secret-result-${sensitive}`);
      expect(client.getMutationCache().getAll(), `fails=${fails}`).toHaveLength(0);
      expect(observer.getCurrentResult()).toMatchObject({ status: "idle", variables: undefined });
    }
  });

  test("unmounting (the observer's last listener leaving) removes it with gcTime 0", async () => {
    const client = new QueryClient();
    const observer = new MutationObserver<string, Error, string>(client, {
      ...SENSITIVE_MUTATION,
      mutationFn: async (value) => value,
    });
    const unsubscribe = observer.subscribe(() => undefined);
    await run(observer, sensitive);
    expect(client.getMutationCache().getAll()).toHaveLength(1);
    unsubscribe();
    await tick();
    expect(client.getMutationCache().getAll()).toHaveLength(0);
  });

  test("the default gcTime keeps it after unmounting (5 minutes in browsers, unlimited in Node)", async () => {
    const client = new QueryClient();
    const observer = new MutationObserver<string, Error, string>(client, {
      mutationFn: async (value) => value,
    });
    const unsubscribe = observer.subscribe(() => undefined);
    await run(observer, sensitive);
    unsubscribe();
    await tick();
    expect(
      client
        .getMutationCache()
        .getAll()
        .map((m) => m.state.variables),
    ).toEqual([sensitive]);
    expect(client.getMutationCache().getAll()[0]?.gcTime).toBeGreaterThan(0);
  });
});

test.describe("M2: the local countdown does not depend on the device wall clock", () => {
  test("monotonic time from receipt, capped at the 5-minute policy", () => {
    expect(CHALLENGE_LIFETIME_MS).toBe(300_000);
    expect(localTimeLeft(1_000, 1_000)).toBe(300_000);
    expect(localTimeLeft(1_000, 61_000)).toBe(240_000);
    expect(localTimeLeft(1_000, 301_000)).toBe(0);
    expect(localTimeLeft(1_000, 400_000)).toBeLessThan(0);
  });

  test("unreliable inputs never end the step locally (null: the API decides)", () => {
    expect(localTimeLeft(null, 5)).toBeNull();
    expect(localTimeLeft(5, null)).toBeNull();
    expect(localTimeLeft(10, 5)).toBeNull(); // a clock going backwards
    expect(localTimeLeft(Number.NaN, 5)).toBeNull();
    expect(localTimeLeft(5, Number.POSITIVE_INFINITY)).toBeNull();
  });

  for (const [name, offset] of [
    ["6 minutes fast", 6 * 60_000],
    ["6 minutes slow", -6 * 60_000],
  ] as const) {
    test(`a device clock ${name} does not change the countdown`, () => {
      const realNow = Date.now;
      Date.now = () => realNow() + offset;
      try {
        const receivedAt = monotonicNow();
        expect(receivedAt).not.toBeNull();
        const left = localTimeLeft(receivedAt, monotonicNow());
        expect(left).toBeGreaterThan(CHALLENGE_LIFETIME_MS - 1_000);
        expect(left).toBeLessThanOrEqual(CHALLENGE_LIFETIME_MS);
      } finally {
        Date.now = realNow;
      }
    });
  }
});

test.describe("L1: the submit guard is synchronous", () => {
  function captureGuard(): SubmitGuard {
    let guard!: SubmitGuard;
    function Probe() {
      guard = useSubmitGuard();
      return null;
    }
    renderToStaticMarkup(createElement(Probe));
    return guard;
  }
  const submitEvent = () => {
    let prevented = 0;
    return {
      event: { preventDefault: () => prevented++ } as unknown as Parameters<
        ReturnType<SubmitGuard["form"]>
      >[0],
      prevented: () => prevented,
    };
  };

  test("two submit events in the same task start one submission", async () => {
    const guard = captureGuard();
    let calls = 0;
    const onSubmit = guard.form(async () => {
      calls++;
      await tick(); // asynchronous validation
    });
    const first = submitEvent();
    const second = submitEvent();
    onSubmit(first.event);
    onSubmit(second.event);
    await tick();
    expect(calls).toBe(1);
    expect(second.prevented()).toBe(1); // never a native submission either

    guard.release();
    onSubmit(submitEvent().event);
    expect(calls).toBe(2);
  });

  test("acquire for buttons; a failing handler releases the guard", async () => {
    const guard = captureGuard();
    expect(guard.acquire()).toBe(true);
    expect(guard.acquire()).toBe(false);
    guard.release();
    const onSubmit = guard.form(async () => {
      throw new Error("validation crashed");
    });
    onSubmit(submitEvent().event);
    await tick();
    expect(guard.acquire()).toBe(true);
  });
});

test.describe("L5: Bengali digits in TOTP codes", () => {
  const BENGALI = "০১২৩৪৫৬৭৮৯"; // ০১২৩৪৫৬৭৮৯

  test("each of the ten Bengali digits maps to its ASCII digit", () => {
    for (let digit = 0; digit <= 9; digit++) {
      const bengali = BENGALI[digit]!;
      expect(normalizeTotpCode(bengali.repeat(6)), `digit ${digit}`).toBe(String(digit).repeat(6));
    }
    expect(normalizeTotpCode(BENGALI.slice(0, 6))).toBe("012345");
    expect(normalizeTotpCode(BENGALI.slice(4))).toBe("456789");
  });

  test("mixed Bengali and ASCII digits, with spaces", () => {
    expect(normalizeTotpCode(`${BENGALI[1]}2${BENGALI[3]}4${BENGALI[5]}6`)).toBe("123456");
    expect(normalizeTotpCode(`${BENGALI[9]}${BENGALI[8]}7 654`)).toBe("987654");
  });

  test("still exactly six digits, nothing else", () => {
    for (const bad of [
      BENGALI.slice(0, 5), // five
      BENGALI.slice(0, 7), // seven
      `${BENGALI.slice(0, 5)}a`, // a letter
      "١٢٣٤٥٦", // Arabic-Indic digits are not converted
      "１２３４５６", // full-width digits are not converted
      `${BENGALI.slice(0, 3)}-${BENGALI.slice(3, 6)}`, // a hyphen
    ]) {
      expect(normalizeTotpCode(bad), bad).toBeNull();
    }
    // What is sent is always ASCII.
    expect(normalizeTotpCode(BENGALI.slice(0, 6))).toMatch(/^[0-9]{6}$/);
  });
});

test.describe("QR safeguard: only printable ASCII is encoded", () => {
  const NON_ASCII_URI = `otpauth://totp/Learning%20Platform:${"অ্য"}@example.test?secret=${SECRET}`;

  test("the setup answer with a non-ASCII or spaced URI is rejected without exposing it", () => {
    for (const uri of [NON_ASCII_URI, `otpauth://totp/Learning Platform:a?secret=${SECRET}`]) {
      let error: unknown;
      try {
        parseSetup({ secret: SECRET, otpAuthUri: uri, expiresAt: EXPIRES });
      } catch (caught) {
        error = caught;
      }
      expect(isApiError(error) && error.code).toBe("client.invalid_response");
      const exposed = `${String(error)} ${JSON.stringify(error)} ${(error as Error).message}`;
      expect(exposed).not.toContain(SECRET);
      expect(exposed).not.toContain("otpauth");
    }
  });

  test("the QR component draws nothing for such a value and shows the safe label", () => {
    const html = renderToStaticMarkup(
      createElement(QrCode, { value: NON_ASCII_URI, label: "QR", unavailableLabel: "Unavailable" }),
    );
    expect(html).not.toContain("<svg");
    expect(html).toContain('role="alert"');
    expect(html).toContain("Unavailable");
    expect(html).not.toContain(SECRET);
    expect(html).not.toContain("otpauth");
  });
});
