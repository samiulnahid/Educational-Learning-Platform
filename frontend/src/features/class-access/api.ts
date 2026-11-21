import type { ApiClient } from "@/lib/api/client";
import type { components, paths } from "@/lib/api/schema";
import {
  parseAccountDetail,
  parseAccountPage,
  parseClassAccess,
} from "@/features/class-access/schemas";

/**
 * Class-access management endpoints (S4.3, S4.4; security-zone §2e). `users.manage-class-access` is
 * SuperAdmin-only and never delegable, and the account list and details need `users.read`; the API
 * decides every request, never this code. Types come from the generated OpenAPI schema. Every
 * response is checked at runtime (as in Roles, decision P9): anything else is
 * `client.invalid_response`. The update runs in the browser through `apiClient` (anti-forgery token,
 * refresh on `401`).
 */

type Schemas = components["schemas"];

export type AccountSummary = Schemas["LearningPlatform.Contracts.Identity.UserSummaryResponse"];
export type AccountDetail = Schemas["LearningPlatform.Contracts.Identity.UserDetailResponse"];
export type ClassAccessResponse =
  Schemas["LearningPlatform.Contracts.Identity.UserClassAccessResponse"];
export type ReplaceClassAccessRequest =
  Schemas["LearningPlatform.Contracts.Identity.ReplaceClassAccessRequest"];

/** The roles whose class access is managed here; SuperAdmin has every class without rows. */
export const MANAGED_ROLES = ["AcademicAdmin", "Marketing", "Student"] as const;
export type ManagedRole = (typeof MANAGED_ROLES)[number];

export const ACCOUNTS_PAGE_SIZE = 20;
/** The API's limit for `search` (`GET /api/v1/users`). */
export const SEARCH_MAX_LENGTH = 100;

export const CLASS_ACCESS_PATHS = {
  users: "/api/v1/users",
  user: "/api/v1/users/{id}",
  classAccess: "/api/v1/users/{id}/class-access",
} as const satisfies Record<string, keyof paths>;

export type AccountPage = {
  items: AccountSummary[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};

export type AccountQuery = { role: ManagedRole; search: string; page: number };

type Signal = { signal?: AbortSignal };
type ReadClient = Pick<ApiClient, "get">;

const withId = (path: string, id: string) => path.replace("{id}", encodeURIComponent(id));

/** One page of accounts of one role, newest first, optionally searched by email or name. */
export async function listAccounts(
  client: ReadClient,
  { role, search, page }: AccountQuery,
  options?: Signal,
): Promise<AccountPage> {
  const query: Record<string, string | number> = { role, page, pageSize: ACCOUNTS_PAGE_SIZE };
  const term = search.trim();
  if (term) query.search = term;
  return parseAccountPage(
    await client.get<unknown>(CLASS_ACCESS_PATHS.users, { query, ...options }),
  );
}

/** One account's details: its status, suspension end, email confirmation and invitation state. */
export async function getAccount(
  client: ReadClient,
  id: string,
  options?: Signal,
): Promise<AccountDetail> {
  return parseAccountDetail(
    await client.get<unknown>(withId(CLASS_ACCESS_PATHS.user, id), options),
  );
}

/**
 * The account's class access: the stored classes, the classes they give now (decided by the server,
 * owner decision D-2) and, for a Student, its declared and primary class (D-1).
 */
export async function getClassAccess(
  client: ReadClient,
  id: string,
  options?: Signal,
): Promise<ClassAccessResponse> {
  return parseClassAccess(
    await client.get<unknown>(withId(CLASS_ACCESS_PATHS.classAccess, id), options),
  );
}

/**
 * Replaces the account's complete class set (`PUT`, CSRF; never retried automatically). `200` with
 * the committed state. Errors: `400 validation.failed`, `403`, `404 identity.user.not_found`,
 * `422 identity.class_access.superadmin_implicit` / `identity.class_access.role_not_eligible`.
 */
export async function replaceClassAccess(
  client: ApiClient,
  id: string,
  classIds: readonly string[],
): Promise<ClassAccessResponse> {
  const request: ReplaceClassAccessRequest = { classIds: [...classIds] };
  return parseClassAccess(
    await client.put<unknown>(withId(CLASS_ACCESS_PATHS.classAccess, id), request),
  );
}
