import type { paths } from "@/lib/api/schema";

/**
 * Authentication contract shared with the API (docs/modules/security-zone.md §5). The error codes are
 * the API's stable `code` values; UI code branches on these, never on titles or details.
 */

/** Request header carrying the anti-forgery token on state-changing requests. */
export const CSRF_HEADER = "X-CSRF-TOKEN";

/** The access-token cookie: the only cookie the Next.js server ever forwards to the API. */
export const ACCESS_TOKEN_COOKIE = "lp_at";

/** Endpoints under this prefix never trigger a session refresh on 401 (no recursion, no masking). */
export const AUTH_PATH_PREFIX = "/api/v1/auth/";

export const AUTH_PATHS = {
  csrf: "/api/v1/auth/csrf",
  login: "/api/v1/auth/login",
  refresh: "/api/v1/auth/refresh",
  logout: "/api/v1/auth/logout",
  forgotPassword: "/api/v1/auth/forgot-password",
  resetPassword: "/api/v1/auth/reset-password",
  acceptInvitation: "/api/v1/auth/accept-invitation",
  twoFactorVerify: "/api/v1/auth/2fa/verify",
} as const satisfies Record<string, keyof paths>; // checked against the generated contract

/**
 * SuperAdmin two-factor endpoints (S2.5, security-zone §2d) outside `/auth/`. Setup and enable accept only the
 * HttpOnly `lp_2fa` challenge cookie (never a session); recovery-code regeneration needs a signed-in SuperAdmin.
 */
export const TWO_FACTOR_PATHS = {
  setup: "/api/v1/me/2fa/setup",
  enable: "/api/v1/me/2fa/enable",
  recoveryCodes: "/api/v1/me/2fa/recovery-codes",
} as const satisfies Record<string, keyof paths>;

/**
 * Printable ASCII without spaces (S2.5, review safeguard): the API percent-encodes the whole provisioning URI, and
 * `qrcode-generator` keeps only the low 8 bits of each character in byte mode, so any other value would silently
 * produce a wrong QR code. Checked when the setup answer is parsed and again before drawing.
 */
export const QR_SAFE_VALUE = /^[\x21-\x7E]+$/;

export const AUTH_ERROR_CODES = {
  /** 403: the anti-forgery token is missing, invalid or bound to another caller. */
  csrfInvalid: "auth.csrf_invalid",
  /** 403: the request's Origin/Referer is not an allowed frontend. Never retried. */
  originInvalid: "auth.origin_invalid",
  /** 401: the refresh token or its session cannot be used; the API cleared the cookies. */
  sessionInvalid: "auth.session_invalid",
  /** 409: another request just rotated the refresh token; nothing changed. */
  refreshInProgress: "auth.refresh_in_progress",
  invalidCredentials: "auth.invalid_credentials",
  tokenInvalid: "auth.token_invalid",
  emailUnavailable: "auth.email_unavailable",
  sessionNotFound: "auth.session_not_found",
  passwordIncorrect: "auth.password_incorrect",
  /** 400: a TOTP or recovery code was not accepted (wrong, malformed or reused); a fresh challenge continues. */
  twoFactorInvalid: "auth.two_factor_invalid",
  /** 400: the two-factor step cannot continue (expired, used, superseded, locked out): sign in again. */
  twoFactorChallengeInvalid: "auth.two_factor_challenge_invalid",
} as const;

export const STATE_CHANGING_METHODS: ReadonlySet<string> = new Set([
  "POST",
  "PUT",
  "PATCH",
  "DELETE",
]);
