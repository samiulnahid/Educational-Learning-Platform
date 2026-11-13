import { z } from "@/lib/zod";

import type { ApiClient } from "@/lib/api/client";
import { ApiError, CLIENT_ERROR_CODES } from "@/lib/api/errors";
import type { components } from "@/lib/api/schema";
import { AUTH_PATHS, QR_SAFE_VALUE, TWO_FACTOR_PATHS } from "@/lib/auth/constants";
import type { CurrentUser } from "@/services/auth";

/**
 * SuperAdmin two-factor authentication (S2.5, security-zone §2d), on the accepted S2.5b contract. Every step after a
 * correct password is carried by the HttpOnly `lp_2fa` challenge cookie (5 minutes, single use, rotated by the API on
 * every step); JavaScript never sees it. The secret and the recovery codes appear only in the one answer that must
 * show them: callers keep them in component state only (never in storage, URLs or logs).
 *
 * Answers are checked at runtime (as S2.2, decision P9): anything else is `client.invalid_response`.
 */

type Schemas = components["schemas"];

export type TwoFactorVerifyRequest =
  Schemas["LearningPlatform.Contracts.Identity.TwoFactorVerifyRequest"];
export type TwoFactorEnableRequest =
  Schemas["LearningPlatform.Contracts.Identity.TwoFactorEnableRequest"];
export type RegenerateRecoveryCodesRequest =
  Schemas["LearningPlatform.Contracts.Identity.RegenerateRecoveryCodesRequest"];

export type TwoFactorStep = "verify" | "setup";

/** The `202` answer of a correct SuperAdmin password: which step comes next, and until when. */
export type TwoFactorChallenge = { step: TwoFactorStep; expiresAt: string };

export type TwoFactorSetup = { secret: string; otpAuthUri: string; expiresAt: string };

const instant = z.string().refine((value) => !Number.isNaN(Date.parse(value)));

const challengeSchema = z.object({ step: z.enum(["verify", "setup"]), expiresAt: instant });

const setupSchema = z.object({
  // 160 bits in base32 (RFC 4648, no padding).
  secret: z.string().regex(/^[A-Z2-7]{16,64}$/),
  // Printable ASCII only (the API percent-encodes it); anything else could not be drawn correctly as a QR code.
  otpAuthUri: z.string().startsWith("otpauth://totp/").regex(QR_SAFE_VALUE),
  expiresAt: instant,
});

const recoveryCodesSchema = z.object({
  recoveryCodes: z.array(z.string().min(1).max(64)).min(1).max(20),
});

/** The `/me`-shaped answer of a completed sign-in: only what the login form relies on is checked. */
const signedInSchema = z.looseObject({
  id: z.string().min(1),
  role: z.string().min(1),
  effectiveLanguage: z.string().min(1),
});

export function parseChallenge(data: unknown): TwoFactorChallenge {
  return parseOrThrow(challengeSchema, data);
}

export function parseSetup(data: unknown): TwoFactorSetup {
  return parseOrThrow(setupSchema, data);
}

export function parseRecoveryCodes(data: unknown): string[] {
  return parseOrThrow(recoveryCodesSchema, data).recoveryCodes;
}

export function parseSignedIn(data: unknown): CurrentUser {
  parseOrThrow(signedInSchema, data);
  return data as CurrentUser;
}

/** Completes the sign-in with exactly one of a TOTP code or a recovery code; `200` with the signed-in user. */
export async function verifyTwoFactor(
  client: ApiClient,
  request: TwoFactorVerifyRequest,
): Promise<CurrentUser> {
  return parseSignedIn(await client.post<unknown>(AUTH_PATHS.twoFactorVerify, request));
}

/** Starts (or restarts) enrollment: a new secret for the authenticator app, shown once. */
export async function setupTwoFactor(client: ApiClient): Promise<TwoFactorSetup> {
  return parseSetup(await client.post<unknown>(TWO_FACTOR_PATHS.setup));
}

/** Finishes enrollment with the first code: 2FA is on, every session ended, the recovery codes (shown once). */
export async function enableTwoFactor(
  client: ApiClient,
  request: TwoFactorEnableRequest,
): Promise<string[]> {
  return parseRecoveryCodes(await client.post<unknown>(TWO_FACTOR_PATHS.enable, request));
}

/** Replaces every recovery code of the signed-in SuperAdmin (password and a current code required). */
export async function regenerateRecoveryCodes(
  client: ApiClient,
  request: RegenerateRecoveryCodesRequest,
): Promise<string[]> {
  return parseRecoveryCodes(await client.post<unknown>(TWO_FACTOR_PATHS.recoveryCodes, request));
}

function parseOrThrow<T>(schema: z.ZodType<T>, data: unknown): T {
  const result = schema.safeParse(data);
  if (result.success) return result.data;
  throw new ApiError({
    status: 200,
    code: CLIENT_ERROR_CODES.invalidResponse,
    title: "The server returned an invalid response",
    cause: result.error,
  });
}
