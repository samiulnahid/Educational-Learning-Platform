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
  /** S4.4: SuperAdmin-only, never delegable (S4-D2); the API checks it on every class-access request. */
  usersManageClassAccess: "users.manage-class-access",
  /** C0 content governance: delegable to AcademicAdmin only; any one of the three opens the content views. */
  contentAuthor: "content.author",
  contentReview: "content.review",
  contentWithdraw: "content.withdraw",
} as const;

export type PermissionCode = (typeof PERMISSIONS)[keyof typeof PERMISSIONS];

/** Whether the user's `/me` permissions include `code` (exact, case-sensitive, like the API). */
export function hasPermission(
  user: { permissions?: readonly string[] | null } | null | undefined,
  code: string,
): boolean {
  return user?.permissions?.includes(code) ?? false;
}

/** The three content permissions (C0 §6): any one of them opens the admin content views. */
export const CONTENT_PERMISSIONS = [
  PERMISSIONS.contentAuthor,
  PERMISSIONS.contentReview,
  PERMISSIONS.contentWithdraw,
] as const;

export function hasAnyContentPermission(
  user: { permissions?: readonly string[] | null } | null | undefined,
): boolean {
  return CONTENT_PERMISSIONS.some((code) => hasPermission(user, code));
}
