import type { ApiClient } from "@/lib/api/client";
import type { components } from "@/lib/api/schema";
import { AUTH_PATHS } from "@/lib/auth/constants";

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

/** `200` with the signed-in user and new cookies; every failure is `401 auth.invalid_credentials`. */
export function login(client: ApiClient, request: LoginRequest): Promise<CurrentUser> {
  return client.post<CurrentUser>(AUTH_PATHS.login, request);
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
