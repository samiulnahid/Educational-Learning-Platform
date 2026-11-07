import { type ApiErrorMessageKey, getUserFacingMessage, isApiError } from "@/lib/api/errors";
import { AUTH_ERROR_CODES } from "@/lib/auth/constants";

export type AuthErrorKey =
  "invalidCredentials" | "tooManyAttempts" | "verificationFailed" | "emailUnavailable";

/**
 * The message for a failed authentication request, in the interface language:
 * - `auth.invalid_credentials`: ONE generic message for every sign-in failure (unknown email, wrong
 *   password, lockout, account status), exactly like the API, so nothing reveals whether an account
 *   exists;
 * - `503 auth.email_unavailable`: emails cannot be sent (the same for every request, so it reveals
 *   nothing about the address);
 * - `429`: wait and try again;
 * - `auth.csrf_invalid` / `auth.origin_invalid` (after the client's own retry): reload and retry;
 * - anything else: the shared API error messages (network, server error, the API's localized detail).
 */
export function authErrorMessage(
  error: unknown,
  t: (key: AuthErrorKey) => string,
  tApi: (key: ApiErrorMessageKey) => string,
): string {
  if (isApiError(error)) {
    if (error.code === AUTH_ERROR_CODES.invalidCredentials) return t("invalidCredentials");
    if (error.code === AUTH_ERROR_CODES.emailUnavailable) return t("emailUnavailable");
    if (error.status === 429) return t("tooManyAttempts");
    if (
      error.code === AUTH_ERROR_CODES.csrfInvalid ||
      error.code === AUTH_ERROR_CODES.originInvalid
    ) {
      return t("verificationFailed");
    }
  }
  return getUserFacingMessage(error, tApi);
}
