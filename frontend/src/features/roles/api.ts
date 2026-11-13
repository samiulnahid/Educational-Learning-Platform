import type { ApiClient } from "@/lib/api/client";
import type { components, paths } from "@/lib/api/schema";
import type { AuthenticatedReadClient, AuthenticatedReadOptions } from "@/lib/api/server";
import { parsePermissions, parseRole, parseRoles } from "@/features/roles/schemas";

/**
 * Role and permission management endpoints (SZ-03, S2.1c; security-zone §7). Every call requires
 * `roles.manage`, which only SuperAdmin holds; the API decides, never this code. Types come from the
 * generated OpenAPI schema. Reads accept either client; the update runs in the browser through
 * `apiClient` (anti-forgery token, refresh on `401`). The reads check the response shape at runtime
 * (decision P9): anything else is `client.invalid_response`.
 */

type Schemas = components["schemas"];

export type RoleResponse = Schemas["LearningPlatform.Contracts.Identity.RoleResponse"];
export type PermissionResponse = Schemas["LearningPlatform.Contracts.Identity.PermissionResponse"];
export type UpdateRolePermissionsRequest =
  Schemas["LearningPlatform.Contracts.Identity.UpdateRolePermissionsRequest"];

export const ROLE_PATHS = {
  roles: "/api/v1/roles",
  rolePermissions: "/api/v1/roles/{id}/permissions",
  permissions: "/api/v1/permissions",
} as const satisfies Record<string, keyof paths>;

/** Either client can read: the browser `apiClient` or `authenticatedServerApiClient`. */
type ReadClient = Pick<ApiClient, "get"> | AuthenticatedReadClient;

/** The four roles in their fixed order, each with `isEditable` and the permissions it holds now. */
export async function listRoles(
  client: ReadClient,
  options?: Pick<AuthenticatedReadOptions, "signal">,
): Promise<RoleResponse[]> {
  return parseRoles(await client.get<unknown>(ROLE_PATHS.roles, options));
}

/** The permission catalog in catalog order: `code`, `group`, `isDelegable` (labels come from the catalogs). */
export async function listPermissions(
  client: ReadClient,
  options?: Pick<AuthenticatedReadOptions, "signal">,
): Promise<PermissionResponse[]> {
  return parsePermissions(await client.get<unknown>(ROLE_PATHS.permissions, options));
}

/**
 * Replaces the complete permission set of an editable role (`PUT`, CSRF). `200` with the committed
 * set (checked like the reads), also when nothing changed. Errors: `400 validation.failed`, `403`, `404 identity.role.not_found`,
 * `422 identity.role.superadmin_protected` / `identity.role.not_editable` /
 * `identity.role.permission_not_delegable`.
 */
export async function updateRolePermissions(
  client: ApiClient,
  roleId: string,
  permissions: readonly string[],
): Promise<RoleResponse> {
  const request: UpdateRolePermissionsRequest = { permissions: [...permissions] };
  return parseRole(
    await client.put<unknown>(
      ROLE_PATHS.rolePermissions.replace("{id}", encodeURIComponent(roleId)),
      request,
    ),
  );
}
