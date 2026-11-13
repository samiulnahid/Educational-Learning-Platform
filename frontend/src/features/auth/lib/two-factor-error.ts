import type { ApiErrorMessageKey } from "@/lib/api/errors";
import { isApiError } from "@/lib/api/errors";
import { AUTH_ERROR_CODES } from "@/lib/auth/constants";
import { type AuthErrorKey, authErrorMessage } from "@/features/auth/lib/auth-error-message";

/**
 * What a failed two-factor request means for the screen (S2.5, the S2.5b error contract):
 * - `400 auth.two_factor_challenge_invalid`: the step cannot continue (expired, used, superseded, locked out or the
 *   account changed): the "step has ended" state with a way back to the login form. It never says which;
 * - `400 auth.two_factor_invalid` (and `validation.failed`): the code was not accepted; the API already rotated the
 *   challenge cookie, so the user simply tries again;
 * - everything else: the shared authentication messages (429 "too many attempts", CSRF/Origin, network, server).
 */
export type TwoFactorFailure = { kind: "expired" } | { kind: "message"; message: string };

export function twoFactorFailure(
  error: unknown,
  codeInvalidMessage: string,
  t: (key: AuthErrorKey) => string,
  tApi: (key: ApiErrorMessageKey) => string,
): TwoFactorFailure {
  if (isApiError(error)) {
    if (error.code === AUTH_ERROR_CODES.twoFactorChallengeInvalid) return { kind: "expired" };
    if (error.code === AUTH_ERROR_CODES.twoFactorInvalid || error.code === "validation.failed") {
      return { kind: "message", message: codeInvalidMessage };
    }
  }
  return { kind: "message", message: authErrorMessage(error, t, tApi) };
}
