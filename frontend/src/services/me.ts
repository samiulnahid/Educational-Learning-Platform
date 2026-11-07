import type { ApiClient } from "@/lib/api/client";
import type { components, paths } from "@/lib/api/schema";
import type { AuthenticatedReadClient, AuthenticatedReadOptions } from "@/lib/api/server";
import type { CurrentUser } from "@/services/auth";

/**
 * Current-user endpoints (`/api/v1/me/*`, security-zone §5.8–§5.10). Types come from the generated
 * OpenAPI schema. `getMe` also runs on the server (`authenticatedServerApiClient`, `no-store`); the
 * other calls run in the browser through `apiClient` (anti-forgery token, refresh on `401`).
 */

type Schemas = components["schemas"];

export type { CurrentUser };
export type UpdateLanguageRequest =
  Schemas["LearningPlatform.Contracts.Identity.UpdateLanguageRequest"];
export type LanguagePreference =
  Schemas["LearningPlatform.Contracts.Identity.LanguagePreferenceResponse"];
export type MySession = Schemas["LearningPlatform.Contracts.Identity.SessionResponse"];
export type RevokedSessions =
  Schemas["LearningPlatform.Contracts.Identity.RevokedSessionsResponse"];
export type ChangePasswordRequest =
  Schemas["LearningPlatform.Contracts.Identity.ChangePasswordRequest"];

const ME_PATHS = {
  me: "/api/v1/me",
  language: "/api/v1/me/language",
  sessions: "/api/v1/me/sessions",
  session: "/api/v1/me/sessions/{id}",
  revokeOthers: "/api/v1/me/sessions/revoke-others",
  password: "/api/v1/me/password",
} as const satisfies Record<string, keyof paths>;

/** Either client can read: the browser `apiClient` or `authenticatedServerApiClient`. */
type ReadClient = Pick<ApiClient, "get"> | AuthenticatedReadClient;

/** The signed-in user; `401` when there is no valid session. */
export function getMe(
  client: ReadClient,
  options?: Pick<AuthenticatedReadOptions, "signal">,
): Promise<CurrentUser> {
  return client.get<CurrentUser>(ME_PATHS.me, options);
}

/** Stores the interface language (`bn`, `en`, or `null` for the platform default). */
export function updateMyLanguage(
  client: ApiClient,
  request: UpdateLanguageRequest,
): Promise<LanguagePreference> {
  return client.put<LanguagePreference>(ME_PATHS.language, request);
}

/** Active sessions, most recently seen first; `isCurrent` marks this one. */
export function listMySessions(
  client: ApiClient,
  options?: Pick<AuthenticatedReadOptions, "signal">,
): Promise<MySession[]> {
  return client.get<MySession[]>(ME_PATHS.sessions, options);
}

/** `204`; `404 auth.session_not_found` otherwise. Ending the current session signs out. */
export function revokeMySession(client: ApiClient, sessionId: string): Promise<void> {
  return client.delete<void>(ME_PATHS.session.replace("{id}", encodeURIComponent(sessionId)));
}

export function revokeMyOtherSessions(client: ApiClient): Promise<RevokedSessions> {
  return client.post<RevokedSessions>(ME_PATHS.revokeOthers);
}

/**
 * `204` with replacement cookies (every other session is ended); `400 auth.password_incorrect` for a
 * wrong current password, `400 validation.failed` for a rejected new one.
 */
export function changeMyPassword(client: ApiClient, request: ChangePasswordRequest): Promise<void> {
  return client.put<void>(ME_PATHS.password, request);
}
