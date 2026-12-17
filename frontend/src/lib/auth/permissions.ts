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
  /** C0 content governance: delegable to AcademicAdmin only; any one of the four opens the content views. */
  contentAuthor: "content.author",
  contentReview: "content.review",
  contentWithdraw: "content.withdraw",
  /** C.2: designate published items as free previews for Students (audited). */
  contentPreview: "content.preview",
  /** L5: configure, publish, unpublish and archive practice quizzes (AcademicAdmin only; audited). */
  quizManage: "quiz.manage",
  /** L6.1: create, edit, publish, unpublish and archive timed tests, and reserve questions for them (AcademicAdmin only). */
  examManage: "exam.manage",
  /** L6: grade written answers (manual grading arrives with L6.3; nothing uses it in L6.1). */
  examGrade: "exam.grade",
} as const;

export type PermissionCode = (typeof PERMISSIONS)[keyof typeof PERMISSIONS];

/** Whether the user's `/me` permissions include `code` (exact, case-sensitive, like the API). */
export function hasPermission(
  user: { permissions?: readonly string[] | null } | null | undefined,
  code: string,
): boolean {
  return user?.permissions?.includes(code) ?? false;
}

/** The four content permissions (C0 §6, C.2): any one of them opens the admin content views. */
export const CONTENT_PERMISSIONS = [
  PERMISSIONS.contentAuthor,
  PERMISSIONS.contentReview,
  PERMISSIONS.contentWithdraw,
  PERMISSIONS.contentPreview,
] as const;

export function hasAnyContentPermission(
  user: { permissions?: readonly string[] | null } | null | undefined,
): boolean {
  return CONTENT_PERMISSIONS.some((code) => hasPermission(user, code));
}

/**
 * L5: whether the admin learning-content pages open at all — any content permission, `quiz.manage`, (L6.1)
 * `exam.manage` or (L6.3) `exam.grade` (quizzes, tests and their grading are on the same anchor pages). What each section offers is decided per
 * permission; the API decides every request.
 */
export function hasContentOrQuizAccess(
  user: { permissions?: readonly string[] | null } | null | undefined,
): boolean {
  return (
    hasAnyContentPermission(user) ||
    hasPermission(user, PERMISSIONS.quizManage) ||
    hasPermission(user, PERMISSIONS.examManage) ||
    hasPermission(user, PERMISSIONS.examGrade)
  );
}
