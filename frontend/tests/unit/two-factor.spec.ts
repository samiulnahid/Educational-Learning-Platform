import { expect, test } from "@playwright/test";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import qrcode from "qrcode-generator";

import { QrCode } from "@/features/auth/components/two-factor/qr-code";
import { twoFactorFailure } from "@/features/auth/lib/two-factor-error";
import {
  createRecoveryCodeSchema,
  createTotpCodeSchema,
  normalizeRecoveryCode,
  normalizeTotpCode,
} from "@/features/auth/schemas/two-factor";
import { ApiError, isApiError } from "@/lib/api/errors";
import { AUTH_PATHS, TWO_FACTOR_PATHS } from "@/lib/auth/constants";
import { login } from "@/services/auth";
import {
  enableTwoFactor,
  parseChallenge,
  parseRecoveryCodes,
  parseSetup,
  regenerateRecoveryCodes,
  setupTwoFactor,
  verifyTwoFactor,
} from "@/services/two-factor";

import { problem, setup } from "./support/fake-api";

/**
 * SuperAdmin two-factor authentication on the client (S2.5c): answer parsing on the S2.5b contract, the token
 * handling of the new endpoints, the input rules, the error mapping and the locally drawn QR code.
 * All secrets and codes here are made-up test values.
 */

const CSRF = "/api/v1/auth/csrf";
const SECRET = "JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP";
const URI = `otpauth://totp/LearningPlatform:admin%40example.test?secret=${SECRET}&issuer=LearningPlatform`;
const EXPIRES = "2026-11-12T10:05:00Z";
const ME = {
  id: "0b5f0e5e-0000-4000-8000-000000000001",
  email: "admin@example.test",
  fullName: "Admin",
  role: "SuperAdmin",
  permissions: [],
  preferredLanguage: null,
  effectiveLanguage: "bn",
  session: { id: "s", accessTokenExpiresAt: EXPIRES },
};
const CODES = Array.from(
  { length: 10 },
  (_, i) => `ABCD-EFGH-IJKL-MN${"234567"[i % 6]}${i % 2 ? "Q" : "R"}`,
);

const invalidResponse = (error: unknown) =>
  isApiError(error) && error.code === "client.invalid_response";

test.describe("login outcome (200 signed in, 202 second step)", () => {
  test("a 200 with the /me shape signs in", async () => {
    const api = setup(() => ({ status: 200, body: ME }));
    const outcome = await login(api.client, { email: "a@b.c", password: "x" });
    expect(outcome).toEqual({ kind: "signedIn", user: ME });
    expect(api.calls.at(-1)).toMatchObject({ method: "POST", path: AUTH_PATHS.login });
  });

  for (const step of ["verify", "setup"] as const) {
    test(`a 202 with step "${step}" is the second step, never a session`, async () => {
      const api = setup(() => ({ status: 202, body: { step, expiresAt: EXPIRES } }));
      const outcome = await login(api.client, { email: "a@b.c", password: "x" });
      expect(outcome).toEqual({ kind: "twoFactor", challenge: { step, expiresAt: EXPIRES } });
    });
  }

  for (const [name, body] of [
    ["an unknown step", { step: "skip", expiresAt: EXPIRES }],
    ["no expiry", { step: "verify" }],
    ["an unparsable expiry", { step: "verify", expiresAt: "soon" }],
    ["neither shape", { ok: true }],
    ["a user without a role", { ...ME, role: "" }],
    ["no body", undefined],
  ] as const) {
    test(`${name} is client.invalid_response`, async () => {
      const api = setup(() => ({ status: body && "step" in body ? 202 : 200, body }));
      const error = await login(api.client, { email: "a@b.c", password: "x" }).catch((e) => e);
      expect(invalidResponse(error)).toBe(true);
    });
  }
});

test.describe("two-factor answers", () => {
  test("challenge, setup and recovery codes parse; anything else is rejected", () => {
    expect(parseChallenge({ step: "setup", expiresAt: EXPIRES })).toEqual({
      step: "setup",
      expiresAt: EXPIRES,
    });
    expect(parseSetup({ secret: SECRET, otpAuthUri: URI, expiresAt: EXPIRES }).secret).toBe(SECRET);
    expect(parseRecoveryCodes({ recoveryCodes: CODES })).toEqual(CODES);

    for (const bad of [
      { secret: "lowercase", otpAuthUri: URI, expiresAt: EXPIRES },
      { secret: SECRET, otpAuthUri: "https://evil.example/qr", expiresAt: EXPIRES },
      { secret: SECRET, otpAuthUri: "otpauth://hotp/x", expiresAt: EXPIRES },
      { secret: SECRET, otpAuthUri: URI },
    ]) {
      expect(invalidResponse(catchSync(() => parseSetup(bad)))).toBe(true);
    }
    for (const bad of [
      {},
      { recoveryCodes: [] },
      { recoveryCodes: [1] },
      { recoveryCodes: Array(21).fill("A") },
    ]) {
      expect(invalidResponse(catchSync(() => parseRecoveryCodes(bad)))).toBe(true);
    }
  });

  test("the paths and bodies match the S2.5b contract", async () => {
    const api = setup((call) => {
      if (call.path === AUTH_PATHS.twoFactorVerify) return { status: 200, body: ME };
      if (call.path === TWO_FACTOR_PATHS.setup) {
        return { status: 200, body: { secret: SECRET, otpAuthUri: URI, expiresAt: EXPIRES } };
      }
      return { status: 200, body: { recoveryCodes: CODES } };
    });

    expect((await verifyTwoFactor(api.client, { code: "123456", recoveryCode: null })).id).toBe(
      ME.id,
    );
    expect((await setupTwoFactor(api.client)).otpAuthUri).toBe(URI);
    expect(await enableTwoFactor(api.client, { code: "123456" })).toEqual(CODES);
    expect(await regenerateRecoveryCodes(api.client, { password: "pw", code: "123456" })).toEqual(
      CODES,
    );

    expect(api.calls.filter((c) => c.path !== CSRF).map((c) => `${c.method} ${c.path}`)).toEqual([
      "POST /api/v1/auth/2fa/verify",
      "POST /api/v1/me/2fa/setup",
      "POST /api/v1/me/2fa/enable",
      "POST /api/v1/me/2fa/recovery-codes",
    ]);
    // Every one is a state-changing request with the anti-forgery token.
    expect(api.calls.filter((c) => c.path !== CSRF).every((c) => c.csrf !== null)).toBe(true);
  });

  test("the token is dropped after verify and enable (the caller changed), kept otherwise", async () => {
    const reply = (path: string) =>
      path === AUTH_PATHS.twoFactorVerify
        ? { status: 200, body: ME }
        : path === TWO_FACTOR_PATHS.setup
          ? { status: 200, body: { secret: SECRET, otpAuthUri: URI, expiresAt: EXPIRES } }
          : path.startsWith("/api/v1/me/2fa/")
            ? { status: 200, body: { recoveryCodes: CODES } }
            : { status: 204 };

    for (const [path, dropped] of [
      [AUTH_PATHS.twoFactorVerify, true],
      [TWO_FACTOR_PATHS.enable, true],
      [TWO_FACTOR_PATHS.setup, false],
      [TWO_FACTOR_PATHS.recoveryCodes, false],
    ] as const) {
      const api = setup((call) => reply(call.path));
      await api.client.post(path, {});
      await api.client.post("/api/v1/me/sessions/revoke-others");
      expect(api.count("GET", CSRF), path).toBe(dropped ? 2 : 1);
    }
  });

  test("a rejected code keeps the token (nothing changed)", async () => {
    const api = setup((call) =>
      call.path === AUTH_PATHS.twoFactorVerify
        ? problem(400, "auth.two_factor_invalid")
        : { status: 204 },
    );
    await verifyTwoFactor(api.client, { code: "000000", recoveryCode: null }).catch(
      () => undefined,
    );
    await api.client.post("/api/v1/me/sessions/revoke-others");
    expect(api.count("GET", CSRF)).toBe(1);
  });
});

test.describe("two-factor input", () => {
  test("TOTP codes: 6 digits, spaces ignored", () => {
    expect(normalizeTotpCode("123456")).toBe("123456");
    expect(normalizeTotpCode(" 123 456 ")).toBe("123456");
    // Review L5: Bengali digits are converted (two-factor-corrections.spec.ts covers all ten).
    expect(normalizeTotpCode("১২৩৪৫৬")).toBe("123456");
    for (const bad of ["", "12345", "1234567", "12345a", "123-456"]) {
      expect(normalizeTotpCode(bad), bad).toBeNull();
    }
    const schema = createTotpCodeSchema((key) => key);
    expect(schema.safeParse({ code: "123 456" }).success).toBe(true);
    expect(schema.safeParse({ code: "12" }).error?.issues[0]?.message).toBe("codeFormat");
  });

  test("recovery codes: 16 base32 characters, any case, hyphens and spaces ignored", () => {
    expect(normalizeRecoveryCode("abcd-efgh-ijkl-mn23")).toBe("ABCDEFGHIJKLMN23");
    expect(normalizeRecoveryCode("ABCD EFGH IJKL MN23")).toBe("ABCDEFGHIJKLMN23");
    for (const bad of ["", "ABCD-EFGH", "ABCD-EFGH-IJKL-MN01", "ABCD-EFGH-IJKL-MN23X"]) {
      expect(normalizeRecoveryCode(bad), bad).toBeNull();
    }
    const schema = createRecoveryCodeSchema((key) => key);
    expect(schema.safeParse({ recoveryCode: "short" }).error?.issues[0]?.message).toBe(
      "recoveryFormat",
    );
  });
});

test.describe("two-factor errors", () => {
  const map = (error: unknown) =>
    twoFactorFailure(
      error,
      "codeInvalid",
      (key) => `auth:${key}`,
      (key) => `api:${key}`,
    );
  const apiError = (status: number, code: string) => new ApiError({ status, code, title: code });

  test("the S2.5b codes map to the screen states, never to raw text", () => {
    expect(map(apiError(400, "auth.two_factor_challenge_invalid"))).toEqual({ kind: "expired" });
    expect(map(apiError(400, "auth.two_factor_invalid"))).toEqual({
      kind: "message",
      message: "codeInvalid",
    });
    expect(map(apiError(400, "validation.failed"))).toEqual({
      kind: "message",
      message: "codeInvalid",
    });
    expect(map(apiError(429, "rate_limit.exceeded"))).toEqual({
      kind: "message",
      message: "auth:tooManyAttempts",
    });
    expect(map(apiError(403, "auth.csrf_invalid"))).toEqual({
      kind: "message",
      message: "auth:verificationFailed",
    });
    expect(map(apiError(0, "client.network_error"))).toEqual({
      kind: "message",
      message: "api:client_network_error",
    });
    expect(map(apiError(500, "server.error"))).toEqual({
      kind: "message",
      message: "api:server_error",
    });
  });
});

test.describe("QR code", () => {
  test("drawn locally as one SVG path of the encoded value, with a quiet zone", () => {
    const html = renderToStaticMarkup(
      createElement(QrCode, { value: URI, label: "QR", unavailableLabel: "none" }),
    );
    expect(html).toMatch(/^<svg[^>]* role="img"[^>]* aria-label="QR"/);
    // No image service, data URL, link or script: only shapes.
    expect(html).not.toMatch(/data:|href=|<image|<script|https?:\/\/(?!www\.w3\.org)/);
    expect(html).not.toContain(SECRET);

    const qr = qrcode(0, "M");
    qr.addData(URI, "Byte");
    qr.make();
    const count = qr.getModuleCount();
    expect(html).toContain(`viewBox="0 0 ${count + 8} ${count + 8}"`);
    let dark = 0;
    for (let row = 0; row < count; row++)
      for (let col = 0; col < count; col++) if (qr.isDark(row, col)) dark++;
    expect((html.match(/M\d+ \d+h1v1h-1z/g) ?? []).length).toBe(dark);
  });
});

function catchSync(run: () => unknown): unknown {
  try {
    run();
  } catch (error) {
    return error;
  }
  return undefined;
}
