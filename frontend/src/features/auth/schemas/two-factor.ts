import { z } from "@/lib/zod";

/**
 * Shapes of the two-factor inputs (S2.5), mirroring the API: a TOTP code is 6 digits (spaces allowed); a recovery
 * code is 16 base32 characters, hyphens and spaces allowed, any case. The API stays the authority and counts every
 * wrong code toward lockout; these checks only stop obviously incomplete input before it is sent.
 */

export type TwoFactorValidationKey = "codeFormat" | "recoveryFormat";

/** Bengali digits ০–৯ (U+09E6–U+09EF), as a Bangla keyboard types them. */
const BENGALI_DIGITS = /[\u09E6-\u09EF]/g;

/**
 * The 6 digits of a TOTP code, or `null`. Bengali digits are converted to ASCII first (review L5): the API accepts
 * ASCII digits only, so what is sent is always `^\d{6}$`.
 */
export function normalizeTotpCode(value: string): string | null {
  const compact = value
    .replace(BENGALI_DIGITS, (digit) => String(digit.charCodeAt(0) - 0x09e6))
    .replace(/\s/g, "");
  return /^[0-9]{6}$/.test(compact) ? compact : null;
}

/** The 16 characters of a recovery code (upper case, no separators), or `null`. */
export function normalizeRecoveryCode(value: string): string | null {
  const compact = value.replace(/[\s-]/g, "").toUpperCase();
  return /^[A-Z2-7]{16}$/.test(compact) ? compact : null;
}

export function createTotpCodeSchema(t: (key: TwoFactorValidationKey) => string) {
  return z.object({
    code: z.string().refine((value) => normalizeTotpCode(value) !== null, t("codeFormat")),
  });
}

export function createRecoveryCodeSchema(t: (key: TwoFactorValidationKey) => string) {
  return z.object({
    recoveryCode: z
      .string()
      .refine((value) => normalizeRecoveryCode(value) !== null, t("recoveryFormat")),
  });
}

export type TotpCodeValues = { code: string };
export type RecoveryCodeValues = { recoveryCode: string };
