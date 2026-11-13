import type { ApiClient } from "@/lib/api/client";
import type { components } from "@/lib/api/schema";
import { AUTH_PATHS } from "@/lib/auth/constants";
import { parseChallenge, parseSignedIn, type TwoFactorChallenge } from "@/services/two-factor";

/**
 * Authentication endpoints (`/api/v1/auth/*`, security-zone §5). Types come from the generated
 * OpenAPI schema (`npm run api:types`). State-changing calls need the browser `apiClient`, which adds
 * the anti-forgery token and drops it again after sign-in, sign-out, reset and invitation acceptance.
 * The CSRF token and the session refresh are handled by `browserAuth` (see `@/lib/api/client`).
 *
 * Every response body is a safe DTO: tokens only ever travel in HttpOnly cookies.
 */

type Schemas = components["schemas"];

export type LoginRequest = Schemas["LearningPlatform.Contracts.Identity.LoginRequest"];
export type CurrentUser = Schemas["LearningPlatform.Contracts.Identity.MeResponse"];
export type ForgotPasswordRequest =
  Schemas["LearningPlatform.Contracts.Identity.ForgotPasswordRequest"];
export type ResetPasswordRequest =
  Schemas["LearningPlatform.Contracts.Identity.ResetPasswordRequest"];
export type AcceptInvitationRequest =
  Schemas["LearningPlatform.Contracts.Identity.AcceptInvitationRequest"];

/**
 * The result of a correct password: the signed-in user (`200`, every role but SuperAdmin), or, for SuperAdmin (S2.5),
 * the second step (`202` with `{ step, expiresAt }` and only the HttpOnly challenge cookie). A challenge is **never**
 * a session: nothing is signed in until the second factor completes.
 */
export type LoginOutcome =
  { kind: "signedIn"; user: CurrentUser } | { kind: "twoFactor"; challenge: TwoFactorChallenge };

/** Every failure is `401 auth.invalid_credentials`. The two answers are told apart by their shape (checked at runtime). */
export async function login(client: ApiClient, request: LoginRequest): Promise<LoginOutcome> {
  const data = await client.post<unknown>(AUTH_PATHS.login, request);
  if (typeof data === "object" && data !== null && "step" in data) {
    return { kind: "twoFactor", challenge: parseChallenge(data) };
  }
  return { kind: "signedIn", user: parseSignedIn(data) };
}

/** Always `204` with both cookies cleared. */
export function logout(client: ApiClient): Promise<void> {
  return client.post<void>(AUTH_PATHS.logout);
}

/** `202` whether or not an account exists; `503 auth.email_unavailable` when email is off. */
export function requestPasswordReset(
  client: ApiClient,
  request: ForgotPasswordRequest,
): Promise<void> {
  return client.post<void>(AUTH_PATHS.forgotPassword, request);
}

/** `204`; an unusable link is `400 auth.token_invalid`. */
export function resetPassword(client: ApiClient, request: ResetPasswordRequest): Promise<void> {
  return client.post<void>(AUTH_PATHS.resetPassword, request);
}

/** `204`; an unusable link is `400 auth.token_invalid`. */
export function acceptInvitation(
  client: ApiClient,
  request: AcceptInvitationRequest,
): Promise<void> {
  return client.post<void>(AUTH_PATHS.acceptInvitation, request);
}
