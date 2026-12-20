/**
 * The audit log's stable identifiers (S2.4, decision D5). Labels come from the `audit` namespace of
 * the `bn`/`en` catalogs, keyed by the code; dots would nest keys, so `auth.sign_in` becomes
 * `auth_sign_in` under `audit.actions`. A code without a label (an event newer than this frontend)
 * is shown as itself, marked `translate="no"` and `lang="en"`.
 */

/**
 * The 66 action codes the backend writes today (PROJECT_STATUS.md: S2.3, the 10 academic ones of L1.2, the 2
 * class-access ones of S4.3, the 11 content ones of C0, the 2 content-file ones of OB-61, the 2 preview ones of C.2,
 * the 7 quiz ones of L5, the 12 test ones of L6.1 and the 3 video ones of L3.1), sorted.
 */
export const AUDIT_ACTIONS = [
  "academic.children_reordered",
  "academic.node_archived",
  "academic.node_created",
  "academic.node_deleted",
  "academic.node_published",
  "academic.node_restored",
  "academic.node_unpublished",
  "academic.node_updated",
  "academic.translation_removed",
  "academic.translation_saved",
  "assessment.cq_part_graded",
  "assessment.question_released",
  "assessment.question_reserved",
  "assessment.quiz_archived",
  "assessment.quiz_created",
  "assessment.quiz_preview_cleared",
  "assessment.quiz_preview_set",
  "assessment.quiz_published",
  "assessment.quiz_unpublished",
  "assessment.quiz_updated",
  "assessment.test_archived",
  "assessment.test_attempt_expired",
  "assessment.test_attempt_grader_assigned",
  "assessment.test_attempt_grader_unassigned",
  "assessment.test_attempt_started",
  "assessment.test_attempt_submitted",
  "assessment.test_created",
  "assessment.test_preview_cleared",
  "assessment.test_preview_set",
  "assessment.test_published",
  "assessment.test_results_released",
  "assessment.test_unpublished",
  "assessment.test_updated",
  "auth.lockout",
  "auth.other_sessions_revoked",
  "auth.password_changed",
  "auth.password_reset_completed",
  "auth.password_reset_failed",
  "auth.password_reset_requested",
  "auth.refresh_token_reused",
  "auth.session_revoked",
  "auth.sign_in",
  "auth.sign_in_failed",
  "auth.sign_out",
  "content.asset_deleted",
  "content.asset_uploaded",
  "content.draft_updated",
  "content.item_archived",
  "content.item_created",
  "content.item_preview_cleared",
  "content.item_preview_set",
  "content.items_reordered",
  "content.revision_requested",
  "content.version_archived",
  "content.version_created",
  "content.version_published",
  "content.version_restored",
  "content.version_retracted",
  "content.version_submitted",
  "content.version_withdrawn",
  "content.video_playback_issued",
  "content.video_playback_rate_limited",
  "content.video_removed",
  "content.video_status_changed",
  "content.video_upload_reserved",
  "identity.class_access_changed",
  "identity.invitation_accept_failed",
  "identity.invitation_accepted",
  "identity.invitation_created",
  "identity.invitation_resent",
  "identity.role_permissions_changed",
  "identity.student_class_access_changed",
  "identity.superadmin_bootstrap_refused",
  "identity.superadmin_bootstrapped",
  "identity.user_sessions_revoked",
  "identity.user_status_changed",
] as const;

export type AuditAction = (typeof AUDIT_ACTIONS)[number];

/** The outcomes of the API (`AuditOutcome`). */
export const AUDIT_OUTCOMES = ["Success", "Failure"] as const;

export type AuditOutcome = (typeof AUDIT_OUTCOMES)[number];

/** The entity types the backend writes today. */
export const AUDIT_ENTITY_TYPES = [
  "user",
  "role",
  "subject",
  "chapter",
  "topic",
  "subtopic",
  "class",
  "content_item",
  "content_version",
  "content_anchor",
  "quiz",
  "test",
  "test_attempt",
  "question_reservation",
] as const;

export type AuditEntityType = (typeof AUDIT_ENTITY_TYPES)[number];

/** `auth.sign_in` → `auth_sign_in` (message keys have no dots). */
export function auditMessageKey(code: string): string {
  return code.replace(/[^A-Za-z0-9]/g, "_");
}

export function isKnownAction(code: string): code is AuditAction {
  return (AUDIT_ACTIONS as readonly string[]).includes(code);
}
