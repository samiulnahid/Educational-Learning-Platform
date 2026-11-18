/**
 * Permission codes the frontend refers to (the API's catalog, security-zone §7). The signed-in user's
 * permissions come from `GET /api/v1/me`, which the API resolves on every request.
 *
 * Like roles, they decide what is SHOWN, never what is allowed: the API authorizes every request.
 */
export const PERMISSIONS = {
  rolesManage: "roles.manage",
  auditRead: "audit.read",
  academicManage: "academic.manage",
  academicPublish: "academic.publish",
} as const;

export type PermissionCode = (typeof PERMISSIONS)[keyof typeof PERMISSIONS];

/** Whether the user's `/me` permissions include `code` (exact, case-sensitive, like the API). */
export function hasPermission(
  user: { permissions?: readonly string[] | null } | null | undefined,
  code: string,
): boolean {
  return user?.permissions?.includes(code) ?? false;
}
