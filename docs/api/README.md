# API Reference

Current endpoints of the LearningPlatform API. Conventions (versioning, errors, paging, validation):
[backend-architecture.md §7](../architecture/backend-architecture.md). The machine-readable contract is
the OpenAPI document at `/swagger/v1/swagger.json` (Development), from which the frontend generates
`frontend/src/lib/api/schema.ts` (`npm run api:types`).

Local base URL: `http://localhost:15080`.

## Conventions in short

- Versioned routes: `/api/v{n}/...`. JSON is camelCase, enums are strings, and dates are ISO 8601 UTC.
- Success responses are returned unwrapped; lists use `PagedResponse<T>`.
- Errors are `application/problem+json` (RFC 9457) with `code`, `traceId` and `correlationId`. Validation errors (400, `validation.failed`) also contain an `errors` map keyed by camelCase field name. This also holds for values in the route and the query (for example `languageCode` of an academic translation route, `missingLanguage`, `version`): they are validated as request objects before the handler runs (L1.2b).
- Every response carries `X-Correlation-Id` (sent by the client when safe, otherwise generated).
- CORS: only explicitly configured origins, with credentials (development: `http://localhost:15300`, `http://localhost:15400`).
- **Authentication (S1.3):** secure by default; only the endpoints marked anonymous below work without a session. The session is carried by `HttpOnly` cookies (`lp_at`, `lp_rt`) that JavaScript never reads; tokens never appear in a response body. Browsers call with `credentials: "include"`.
- **State-changing requests** (POST, PUT, PATCH, DELETE) need an allowed `Origin` (or `Referer`) and `X-CSRF-TOKEN` from `GET /api/v1/auth/csrf`; otherwise `403 auth.origin_invalid` / `403 auth.csrf_invalid`. Fetch a new token after sign-in and sign-out, and once more after `auth.csrf_invalid`.
- **Rate limits** (per client IP, per API instance): `429 rate_limit.exceeded` with `Retry-After`.
- Language: send `Accept-Language` (`bn` or `en`; both frontend clients always do). Otherwise the platform default language applies. The language used is returned in `Content-Language`. ProblemDetails `title`/`detail` are localized; `code` never changes with the language. Incoming JSON strings are normalized to Unicode NFC. Details: [localization.md](../architecture/localization.md).

## Endpoints

| Method | Path | Auth | Response | Purpose |
|---|---|---|---|---|
| GET | `/api/v1/system/info` | anonymous | `SystemInfoResponse` | Service name, build version, server time (UTC) |
| GET | `/api/v1/system/health` | anonymous | `HealthReportResponse` | Dependency health for applications. Always 200 when the API answers; read `status` |
| GET | `/api/v1/localization` | anonymous | `LocalizationSettingsResponse` | Platform default language and the enabled languages |
| GET | `/health/live` | anonymous | `HealthReportResponse` (no checks) | Liveness probe (infrastructure) |
| GET | `/health/ready` | anonymous | `HealthReportResponse` | Readiness probe (infrastructure). 200 when all checks are healthy, 503 otherwise |
| GET | `/swagger`, `/swagger/v1/swagger.json` | anonymous | – | Swagger UI and OpenAPI document (Development only) |
| GET | `/api/v1/auth/csrf` | anonymous (60/min) | `CsrfTokenResponse` | Anti-forgery token for `X-CSRF-TOKEN`; sets the `lp_csrf` cookie |
| POST | `/api/v1/auth/login` | anonymous, CSRF (10/min, 5 per email per 5 min) | `MeResponse` | Body `LoginRequest`. Sets `lp_at` and `lp_rt`. Every failure is `401 auth.invalid_credentials` |
| POST | `/api/v1/auth/refresh` | anonymous, CSRF (30/min) | `204` | Rotates `lp_rt` (cookie only) and sets new cookies. `401 auth.session_invalid` (cookies cleared), `409 auth.refresh_in_progress` (another tab just refreshed; retry the original request) |
| POST | `/api/v1/auth/logout` | anonymous, CSRF (20/min) | `204` | Revokes the caller's own session; always clears both cookies |
| POST | `/api/v1/auth/forgot-password` | anonymous, CSRF (5 per 15 min, 3 per address per hour) | `202` | Body `ForgotPasswordRequest`. Always the same answer; only an eligible account gets a reset email. `503 auth.email_unavailable` while email delivery is disabled |
| POST | `/api/v1/auth/reset-password` | anonymous, CSRF (5 per 15 min) | `204` | Body `ResetPasswordRequest`. Password replaced, every session revoked, cookies cleared. `400 auth.token_invalid` for any unusable link; `400 validation.failed` (`newPassword`) when the policy rejects the password (the link stays usable) |
| POST | `/api/v1/auth/accept-invitation` | anonymous, CSRF (10 per 15 min) | `204` | Body `AcceptInvitationRequest`. Sets the password and confirms the email; the role is unchanged; sign in afterwards. `400 auth.token_invalid`; `400 validation.failed` (`password`) |
| POST | `/api/v1/users/invitations` | session + `users.invite`, CSRF (10 per hour) | `201 InvitationResponse` | Body `CreateInvitationRequest` (`type`: `AcademicAdmin` in S1; the role is derived by the server). `403` (permission or type not allowed), `409 identity.account.email_taken`, `503 auth.email_unavailable`. Never returns the token |
| POST | `/api/v1/users/{id}/invitations/resend` | session + `users.invite`, CSRF (3 per invitation per hour) | `202 InvitationResponse` | New link for a pending invitation (earlier links stop working). `404 identity.invitation.not_found`, `503 auth.email_unavailable` |
| GET | `/api/v1/users` | session + `users.read` | `PagedResponse<UserSummaryResponse>` | Query `page`, `pageSize` (≤ 100), `sort` (`createdAt`, `fullName`, `email`, `lastLoginAt`, `-` descending; default `-createdAt`), `search` (≤ 100, email or name), `role`, `status`, `invitationPending`. Deleted accounts excluded. S1: SuperAdmin only |
| GET | `/api/v1/users/{id}` | session + `users.read` | `UserDetailResponse` | `404 identity.user.not_found` (unknown, deleted, not visible) |
| POST | `/api/v1/users/{id}/status` | session + `users.manage-status`, CSRF | `UserDetailResponse` | Body `ChangeUserStatusRequest`. A non-active status revokes every session and invalidates every outstanding link. `400`, `403 identity.user.unblock_forbidden`, `404`, `422 identity.user.self_change_forbidden` / `identity.user.last_superadmin` / `identity.user.superadmin_protected` |
| GET | `/api/v1/users/{id}/class-access` | session + `users.manage-class-access` (SuperAdmin only) | `UserClassAccessResponse` | S4.3; S4.4 adds `effectiveClassIds` (the classes the stored access gives now, decided by the server) and `student` (a Student's declared and primary class; `null` for staff). The stored classes in grade order: an AcademicAdmin's or Marketing account's assignments, or a Student's approved classes. `404 identity.user.not_found` (unknown, deleted), `422 identity.class_access.superadmin_implicit` |
| PUT | `/api/v1/users/{id}/class-access` | session + `users.manage-class-access` (SuperAdmin only, never delegable), CSRF | `UserClassAccessResponse` | S4.3. Body `ReplaceClassAccessRequest` (`classIds`); replaces the complete set (empty removes everything). Students: added classes are approved, removed ones revoked (the row stays; revoking the primary class clears it). Audited as `identity.class_access_changed` or `identity.student_class_access_changed` in the same transaction; a no-op writes nothing. Applies from the account's next request. `400 validation.failed` (missing list, unknown or duplicate class, more than 8), `403`, `404 identity.user.not_found`, `422 identity.class_access.superadmin_implicit` (also the caller's own account) / `identity.class_access.role_not_eligible` |
| GET | `/api/v1/me` | session | `MeResponse` | The signed-in user; `studentClassAccess` for Students only (S4.3), otherwise `null` |
| GET | `/api/v1/me/sessions` | session | `SessionResponse[]` | The caller's active sessions, most recently seen first; `isCurrent` marks this one |
| DELETE | `/api/v1/me/sessions/{id}` | session, CSRF | `204` | Ends one of the caller's own sessions (the current one: sign-out, cookies cleared). `404 auth.session_not_found` (unknown, ended or another user's) |
| POST | `/api/v1/me/sessions/revoke-others` | session, CSRF | `RevokedSessionsResponse` | Ends every other session of the caller |
| PUT | `/api/v1/me/password` | session, CSRF (5 per user per 15 min) | `204` | Body `ChangePasswordRequest`. Every session ends; a new one is issued with new `lp_at` / `lp_rt`. `400 auth.password_incorrect`, `400 validation.failed` (`newPassword`), `401 auth.session_invalid` |
| POST | `/api/v1/users/{id}/sessions/revoke` | session + `sessions.manage`, CSRF | `RevokedSessionsResponse` | Ends every session of the account; status, stamp and links unchanged. `404`, `422` (own account, SuperAdmin) |
| GET | `/api/v1/roles` | session + `roles.manage` | `RoleResponse[]` | The four roles in fixed order with `isEditable` and the permissions each holds now (SuperAdmin all, not editable; Student none, not editable) |
| GET | `/api/v1/permissions` | session + `roles.manage` | `PermissionResponse[]` | The permission catalog in catalog order: `id`, `code`, `group`, `isDelegable`, and `delegableTo` (the role names it may be granted to under the per-role delegation policy, OB-59; empty for SuperAdmin-only permissions). Labels come from the `bn`/`en` catalogs, keyed by `code` |
| PUT | `/api/v1/roles/{id}/permissions` | session + `roles.manage`, CSRF | `RoleResponse` | Body `UpdateRolePermissionsRequest`; replaces the complete set of AcademicAdmin or Marketing. `400 validation.failed` (missing list, unknown code, duplicate, more entries than the catalog has (10 since L1.1)), `404 identity.role.not_found`, `422 identity.role.superadmin_protected` / `identity.role.not_editable` (Student) / `identity.role.permission_not_delegable` (SuperAdmin-only) / `identity.role.permission_not_delegable_to_role` (OB-59: for example `academic.manage` or `users.read` for Marketing, `marketing.manage` for AcademicAdmin). No change: `200`, nothing written or audited |
| GET | `/api/v1/audit-logs` | session + `audit.read` (SuperAdmin only) | `AuditLogPageResponse` | Newest first (`occurred_at DESC, id DESC`), summary fields only. Filters (exact, AND): `action`, `outcome`, `actorUserId`, `entityType`, `entityId` (requires `entityType`), `from`/`to` (UTC, inclusive). `pageSize` 1–100 (default 20). **Cursor pagination** (the approved exception to `PagedResponse`): pass `nextCursor` with the same filters; integrity-protected, filter-bound, valid 24 h. `400 validation.failed`, `400 audit.cursor_invalid`, `403` |
| GET | `/api/v1/audit-logs/{id}` | session + `audit.read` (SuperAdmin only) | `AuditLogDetailResponse` | Every field, including IP address, user agent, correlation id, `changes` and `metadata` (email addresses in those masked, `a***@example.com`). `404 audit.log.not_found`, `403` |
| GET | `/api/v1/me/academic/classes` | session, **Student role only** (`StudentOnly`; staff `403`) | `PagedResponse<StudentClassResponse>` | C.1a. The signed-in Student's approved classes in grade order (`id`, `grade`); an empty list without approved access, with an unconfirmed email or an unusable account. `no-store` |
| GET | `/api/v1/me/academic/classes/{classId}/subjects` | session, Student role only | `PagedResponse<StudentSubjectResponse>` | C.1a. The visible subjects of an approved class in display order: `id`, `classId`, `text` (`name`, `description`, `language`, `isFallback`), `groups`. Any other class `404 academic.class.not_found`. `no-store` |
| GET | `/api/v1/me/academic/subjects/{subjectId}` | session, Student role only | `StudentSubjectDetailResponse` | C.1a. A visible subject: `id`, `classId`, `classGrade`, `text`, `groups`. Missing, hidden or in another class: `404 academic.subject.not_found`. `no-store` |
| GET | `/api/v1/me/academic/subjects/{subjectId}/chapters` | session, Student role only | `PagedResponse<StudentChapterResponse>` | C.1a. The visible chapters of a visible subject in display order (`id`, `text`); else `404 academic.subject.not_found`. `no-store` |
| GET | `/api/v1/me/academic/chapters/{chapterId}` | session, Student role only | `StudentChapterDetailResponse` | C.1a. A visible chapter: `id`, `text`, `subjectId`, `subjectText`, `classId`, `classGrade`. Missing, hidden or in another class: `404 academic.chapter.not_found`. `no-store` |
| GET | `/api/v1/me/academic/chapters/{chapterId}/topics` | session, Student role only | `PagedResponse<StudentTopicResponse>` | C.1a. The visible topics of a visible chapter in display order, each with its visible `subtopics` in display order (at most 100 per topic, the academic child limit); else `404 academic.chapter.not_found`. `no-store` |
| GET | `/api/v1/academic/editions` | session + `academic.manage` | `PagedResponse<CurriculumEditionResponse>` | L1.2a. The curriculum editions (one provisional NCTB Bangla Version edition, `NCTB-BN-INITIAL`), ordered by code |
| GET | `/api/v1/academic/classes` | session + `academic.manage` | `PagedResponse<ClassSummaryResponse>` | L1.2a. Classes 5–12 in the caller's class scope, with non-deleted subject counts by status; optional `editionId` |
| GET | `/api/v1/academic/classes/{classId}/subjects` | session + `academic.manage` | `PagedResponse<AcademicNodeSummaryResponse>` | L1.2a. In display order; filters `editionId`, `status`, `group`, `missingLanguage`; `page`, `pageSize` (1–100). `404 academic.class.not_found` |
| POST | `/api/v1/academic/classes/{classId}/subjects` | session + `academic.manage`, CSRF | `201 AcademicNodeDetailResponse` | L1.2a. Body `CreateSubjectRequest`; a Draft at the end of the list. `400`, `404 academic.class.not_found` / `academic.edition.not_found`, `409 academic.subject.code_taken`, `422 academic.edition.not_active` / `academic.subject.groups_not_allowed` (below Class 9) / `academic.node.child_limit_reached` (100) |
| PUT | `/api/v1/academic/classes/{classId}/subjects/order` | session + `academic.manage`, CSRF | `PagedResponse<AcademicNodeSummaryResponse>` | L1.2a. Body `ReorderSubjectsRequest`: every non-deleted subject of the edition (Archived included) with its version. `409 academic.reorder.siblings_mismatch` / `academic.node.version_conflict`. Same order: nothing written or audited |
| GET | `/api/v1/academic/subjects/{id}` | session + `academic.manage` | `AcademicNodeDetailResponse` | L1.2a. `404 academic.subject.not_found` (unknown, deleted or out of class scope) |
| PUT | `/api/v1/academic/subjects/{id}` | session + `academic.manage`, CSRF | `AcademicNodeDetailResponse` | L1.2a. Body `UpdateSubjectRequest` (code, groups, version; never the class or edition). `409` version or code, `422` archived or groups below Class 9 |
| PUT | `/api/v1/academic/subjects/{id}/translations/{languageCode}` | session + `academic.manage`, CSRF | `AcademicNodeDetailResponse` | L1.2a. Body `SaveAcademicTranslationRequest`: add (no version) or replace (the translation's version); otherwise `409`. `400` language not enabled, `422` archived |
| DELETE | `/api/v1/academic/subjects/{id}/translations/{languageCode}?version=` | session + `academic.manage`, CSRF | `AcademicNodeDetailResponse` | L1.2a. `404 academic.translation.not_found`, `409`, `422 academic.translation.required_language` (a required translation of a Published subject) |
| POST | `/api/v1/academic/subjects/{id}/publish`, `/unpublish` | session + `academic.manage` **and** `academic.publish`, CSRF | `AcademicNodeDetailResponse` | L1.2a. Body `AcademicVersionRequest`. Publish needs the edition-primary and platform-default translations (`422 academic.node.translation_required`); `422 academic.node.invalid_transition` |
| POST | `/api/v1/academic/subjects/{id}/archive`, `/restore` | session + `academic.manage`, CSRF | `AcademicNodeDetailResponse` | L1.2a. Archiving a Published subject also needs `academic.publish` (`403 auth.forbidden`); `422 academic.node.invalid_transition` |
| DELETE | `/api/v1/academic/subjects/{id}?version=` | session + `academic.manage`, CSRF | `204` | L1.2a. Soft delete only: a never-published Draft without chapters and not referenced (`422 academic.node.previously_published` / `has_children` / `referenced`); never a hard delete |
| GET, POST | `/api/v1/academic/subjects/{id}/chapters`, `/chapters/{id}/topics`, `/topics/{id}/subtopics` | session + `academic.manage` (POST: CSRF) | `PagedResponse<AcademicNodeSummaryResponse>`; POST `201 AcademicNodeDetailResponse` | L1.2b. The children of a parent in display order (filters `status`, `missingLanguage`; `page`, `pageSize` 1–100). POST body `CreateAcademicNodeRequest` (translations): a Draft at the end. `404` of the parent's level (`academic.subject.not_found`, `academic.chapter.not_found`, `academic.topic.not_found`; also out of class scope), `422 academic.node.parent_archived` (the parent or ANY ancestor is Archived, Rule A) / `academic.edition.not_active` / `academic.node.child_limit_reached` (100) |
| PUT | `/api/v1/academic/subjects/{id}/chapters/order`, `/chapters/{id}/topics/order`, `/topics/{id}/subtopics/order` | session + `academic.manage`, CSRF | `PagedResponse<AcademicNodeSummaryResponse>` | L1.2b. Body `ReorderAcademicNodesRequest`: every non-deleted child (Archived included) with its version. `409 academic.reorder.siblings_mismatch` / `academic.node.version_conflict`; `422 academic.node.parent_archived` when the DIRECT parent is Archived (Rule B; a higher Archived ancestor does not prevent it). Same order: nothing written or audited |
| GET | `/api/v1/academic/chapters/{id}`, `/topics/{id}`, `/subtopics/{id}` | session + `academic.manage` | `AcademicNodeDetailResponse` | L1.2b. With `ancestors` (subject first). `404` of the level |
| PUT, DELETE | `/api/v1/academic/{chapters\|topics\|subtopics}/{id}/translations/{languageCode}` | session + `academic.manage`, CSRF | `AcademicNodeDetailResponse` | L1.2b. As for subjects: add (no version) or replace (its version), remove (`?version=`); `409`, `422 academic.node.archived_read_only` / `academic.translation.required_language` |
| POST | `/api/v1/academic/{chapters\|topics\|subtopics}/{id}/publish`, `/unpublish`, `/archive`, `/restore` | as for subjects (publish and unpublish also `academic.publish`; archiving a Published item also needs it) | `AcademicNodeDetailResponse` | L1.2b. Publish needs the required translations; publish and restore are refused when the parent or ANY ancestor is Archived (`422 academic.node.parent_archived`, Rule A). A Published item under a non-Published ancestor has `visibility` `HiddenByAncestor` |
| DELETE | `/api/v1/academic/{chapters\|topics\|subtopics}/{id}?version=` | session + `academic.manage`, CSRF | `204` | L1.2b. Soft delete of a never-published Draft without children and not referenced; never a hard delete |
| PUT | `/api/v1/me/language` | session, CSRF (20/min) | `LanguagePreferenceResponse` | Body `UpdateLanguageRequest` (`bn`, `en` or `null`; enabled languages only) |

**Student browsing rules (C.1a):** every route is for the Student role only and resolves the Student from the session; the class scope (approved access, an active account, a confirmed email) is applied inside every query. An item is *visible* when it and every ancestor are Published (not deleted), its subject's edition is Active, and it and every ancestor have a translation in the Student fallback chain. Lists are paged (`page` from 1, `pageSize` 1–100, default 20; otherwise `400 validation.failed`) in display order, then id; `totalCount` counts exactly the visible items. Names come in the interface language, else the platform default, else the edition's primary language (`isFallback` when not the interface language); only the shown text is returned, never statuses, versions, codes or other translations. One response holds at most 100 items, plus at most 100 subtopics per topic on the topics route.

**Academic endpoints, cross-checked in L1.4 (2026-11-18):** the rows above cover all 47 academic routes of
`AcademicReferenceController`, `SubjectsController` and `AcademicHierarchyController`. The real API (disposable
infrastructure) behaved as documented for every case exercised by
`frontend/tests/e2e/integration/real-api-academic.spec.ts`.

- **Status and code asserted on the API:**
  - `403 auth.forbidden` without `academic.manage`, for publish without `academic.publish`, and for archiving a
    Published item without it;
  - `400 validation.failed` with `errors.code`;
  - `422 academic.subject.groups_not_allowed`;
  - `422 academic.node.previously_published`;
  - `422 academic.node.parent_archived` for a reorder under an archived direct parent (Rule B), and `200` under a Draft
    parent with an archived grandparent;
  - `409 academic.node.version_conflict` for a stale reorder;
  - `403 auth.csrf_invalid` and `403 auth.origin_invalid` on academic writes;
  - `201` for every create.
- **Checked only through the localized message in the interface** (that is, the error code; the statuses listed in the
  table come from this contract and the backend integration tests): `academic.subject.code_taken`,
  `academic.translation.required_language`, `academic.node.version_conflict` for a translation,
  `academic.node.has_children`, and `academic.node.parent_archived` for create, publish and restore (Rule A).

No contract change was needed.

### Content governance (C0, admin only)

Paths below are relative to `/api/v1/content/items` (`...` is `/{itemId}/versions/{versionId}`); session required; writes need a frontend Origin and a CSRF token and carry the
current opaque `version` token (`409 content.version.version_conflict` when stale). Items outside the caller's class
scope, and versions the caller may not see (C0 §6: a Draft only for its author and SuperAdmin; a Retracted or
Retracted-then-Archived version only for the author and `content.review` holders), are answered exactly like missing
ones (`404`). Every write is audited in the same transaction (`content.*` actions, entity types `content_item` and
`content_version`). The Student reads (C.2) are listed under "Student published content" below.

| Method | Path | Permission | Response | Purpose |
|---|---|---|---|---|
| GET | `/api/v1/content/items?anchorKind=&anchorId=&page=&pageSize=` | any content permission | `PagedResponse<ContentItemSummaryResponse>` | Items of one Class, Subject, Chapter, Topic or Subtopic with a visible version, newest first. `404 content.anchor.not_found`. L2.1: `&kind=` filters TextNotes by kind (`400 validation.failed` for an unknown kind, or with a `contentType` other than `TextNote`); each summary carries `kind` (null for questions) and `sortOrder` |
| POST | `/api/v1/content/items` | `content.author` | `201 ContentItemDetailResponse` | Body `CreateTextNoteRequest`: a TextNote item and its first Draft. The anchor need not be published yet. L2.1: optional `kind` (default `Note`) |
| GET | `/{itemId}` | any content permission | `ContentItemDetailResponse` | The item with its visible versions (each with `languages` and its review decisions); `translations` only for the open (Draft/Submitted) and the Published version, `null` for the others. Write responses have the same shape |
| GET | `/{itemId}/versions/{versionId}` | any content permission | `ContentVersionResponse` | One visible version of this item with its full text (`Cache-Control: no-store`). A version of another item, or one the caller may not see: `404 content.version.not_found` |
| POST | `/{itemId}/archive` | `content.withdraw` | `ContentItemDetailResponse` | Final. `422 content.item.has_open_version`, `422 content.item.has_published_version` |
| PUT | `/{itemId}/preview` | `content.preview` | `ContentItemDetailResponse` | C.2. Body `SetContentPreviewRequest { preview, version }` (the item's token): sets or clears the free-preview designation. Setting needs a Published version on a publishable anchor: `422 content.preview.not_published`, `422 content.anchor.not_published`, `422 content.anchor.edition_not_active`; `422 content.item.archived`. The same value again changes nothing (no audit). Audited as `content.item_preview_set` / `content.item_preview_cleared`. Item summaries carry `isPreview` |
| POST | `/{itemId}/versions` | `content.author` | `201 ContentItemDetailResponse` | Body `{ sourceVersionId, version }` (the item's token): a new Draft copied from a visible version. `409 content.item.open_version_exists`, `422 content.item.archived` |
| PUT | `/{itemId}/versions/{versionId}` | `content.author`, the author | `ContentItemDetailResponse` | Body `{ version, translations }`: replaces the Draft's translations. `422 content.version.not_editable`. L2.1: optional `kind` changes a Draft's kind (audited as `previousKind` → `kind` in `content.draft_updated`); a new version keeps its source's kind |
| POST | `/{itemId}/versions/{versionId}/submit` | `content.author`, the author | `ContentItemDetailResponse` | Draft → Submitted; snapshots the platform default language, which must be present (`422 content.translation.required_language`) |
| POST | `.../retract` | `content.author`, the author | `ContentItemDetailResponse` | Submitted → Retracted (final) |
| POST | `.../request-revision` | `content.review`, not the author | `ContentItemDetailResponse` | Body `{ version, comment }` |
| POST | `.../approve-and-publish` | `content.review`, not the author | `ContentItemDetailResponse` | One step (OB-38). The previous Published version becomes Superseded. `422 content.anchor.not_published`, `422 content.anchor.edition_not_active` |
| POST | `.../withdraw` | `content.withdraw` | `ContentItemDetailResponse` | Body `{ version, category, reason }`; category `FactualError`, `Inappropriate`, `Copyright` or `Other` |
| POST | `.../restore` | `content.review`, not the author | `ContentItemDetailResponse` | Body `{ version, reason }`: a Superseded version is published again while nothing is published. `422 content.restore.published_version_exists`, `422 content.restore.target_not_restorable` |
| POST | `.../archive` | `content.author`, the author | `ContentItemDetailResponse` | Draft or Retracted → Archived (final) |

**Lesson order (L2.1).** Route `/api/v1/content/anchors/{anchorKind}/{anchorId}/lessons`; the lessons are the Active
TextNote items anchored exactly there, in the order Students see them (`sortOrder`, then creation). The order token is
computed from the lessons the caller can see, so it differs between viewers.

| Method | Path | Permission | Response | Purpose |
|---|---|---|---|---|
| GET | `.../lessons` | any content permission | `ContentLessonOrderResponse { anchorKind, anchorId, items, version }` | The lessons the caller can see, in order, with the order token (`no-store`). `404 content.anchor.not_found` outside the caller's scope |
| PUT | `.../lessons/order` | `content.author` | `ContentLessonOrderResponse` | Body `ReorderContentLessonsRequest { itemIds, version }`: every listed lesson exactly once (1–200 distinct ids). Not reviewed; audited as `content.items_reordered` (entity type `content_anchor`, `changes.from`/`changes.to`). Only the listed lessons move, among the positions they already hold; lessons the caller cannot see keep theirs. The same order again changes nothing and writes no audit. `409 content.order.conflict` (stale token: another reorder, or a lesson added, published or removed), `422 content.order.items_mismatch` (a missing, extra, duplicated or foreign id), `400 validation.failed` |

Reviewer ≠ author holds for every role, SuperAdmin included: `422 content.review.self_review_forbidden` (and the
database refuses it again). Other codes: `403 content.version.author_only`, `422 content.version.invalid_transition`,
`422 content.item.archived`, `404 content.item.not_found`, `404 content.version.not_found`, `403 auth.forbidden`
(no content permission). Deleting an L1 node that content is anchored to is refused with `422 academic.node.referenced`.

**Video lessons (L3.1, admin only).** A video lesson is a content item with `contentType: "Video"` and the whole C0
workflow above (versions, submit, independent review, approve and publish, withdraw, restore, archive, class scope,
audit). It is anchored only to a Topic or Subtopic (owner decision D2), and its translations are a title and a
description. Each version in `ContentItemDetailResponse` carries `video` (`ContentVideoResponse`: `id`, `status`
`Reserved|AwaitingUpload|Processing|Ready|Failed`, `failureCode` `ProviderError|TooLarge|TooLong|Missing`, `maxBytes`,
`maxDurationSeconds`, `sizeBytes`, `durationSeconds`, `uploadExpiresAt`, `statusChangedAt`, `readyAt`), or `null`. The
provider's video id and any upload address are never part of it. Submit, approve-and-publish and restore need a
`Ready` video (`422 content.video.not_ready`; the database refuses the same). A new version links its source's video
while that video is still usable. The limits are configuration (`Video:MaxUploadBytes`, default 2 GiB;
`Video:MaxDurationSeconds`, default 3600; owner decision D3) and are recorded on each video when it is reserved. Paths
are relative to `/api/v1/content/videos` (`...` is `/{itemId}/versions/{versionId}`). Every response is `no-store`,
and writes need a frontend Origin and a CSRF token.

| Method | Path | Permission | Response | Purpose |
|---|---|---|---|---|
| POST | `/api/v1/content/videos` | `content.author` | `201 ContentItemDetailResponse` | Body `CreateVideoRequest { anchorKind, anchorId, translations }`: a Video item and its first Draft, with no video yet. `422 content.video.anchor_not_allowed` for a Class, Subject or Chapter anchor |
| PUT | `...` | `content.author`, the author | `ContentItemDetailResponse` | Body `SaveVideoDraftRequest { version, translations }`: replaces the Draft's title and description. `422 content.item.wrong_content_type` for another type |
| POST | `.../upload` | `content.author`, the author | `ContentVideoUploadResponse { video, uploadUrl, uploadExpiresAt }` | Body `ReserveVideoUploadRequest { version, sizeBytes }` (the Draft's token and the file's exact size in bytes, > 0; L3.2a): reserves a new video for the Draft (audited as `content.video_upload_reserved`) and returns a one-time resumable upload address for exactly that many bytes. Send the file with tus 1.0.0 before `uploadExpiresAt` (`HEAD` for the offset, then `PATCH` chunks; never create a new upload). A relative address is the API's own development address (send the session and the CSRF token); an absolute `https` address is the provider's (send no cookie and no header of ours). The new video replaces the Draft's earlier one. `400 content.video.too_large` (the size is over the video limit; nothing is reserved). The provider's id always comes from the provider, never from the browser, and the address is never stored, logged or audited. `409 content.video.upload_in_progress` (another reservation for this Draft is being prepared), `409 content.version.version_conflict`, `503 content.video.provider_unavailable` (the reservation ends `Abandoned`) |
| POST | `.../refresh` | any content permission; the version must be visible | `ContentVideoResponse` | Asks the provider for a pending video's state and records a change (audited as `content.video_status_changed`, only when the status changes). A size or duration over the video's limits ends `Failed` (`TooLarge`, `TooLong`). A finished video (`Ready`, `Failed`) is answered as recorded. `404 content.video.not_found` (no video), `503 content.video.provider_unavailable` |
| DELETE | `.../video` | `content.author`, the author | `204` | Unlinks the Draft's video (audited as `content.video_removed`). The video record is kept, so L3.2 can delete the provider's copy. `404 content.video.not_found` |
| POST | `.../preview` | any content permission; the version must be visible | `ContentVideoPreviewResponse { provider, url, expiresAt }` | A short-lived staff preview of a `Ready` video, so a reviewer sees what was submitted. Not audited (it changes nothing). `422 content.video.not_ready`, `404 content.video.not_found`. Never for Students |

The other codes are those of C0: `404` outside the caller's scope or for a version they may not see, `403
content.version.author_only`, `422 content.version.not_editable`, `403 auth.forbidden` and `403 auth.csrf_invalid`.
**Development fake provider (TEST/DEV ONLY):** with `Video:Provider` = `Fake` (allowed only in the Development and
Testing environments; otherwise the API refuses to start), the upload address is relative:
`/api/v1/content/video-uploads/fake/{token}`, a tus 1.0.0 upload like the provider's (L3.2a). `HEAD` answers
`Upload-Offset` (bytes received) and `Upload-Length`. `PATCH` with `Tus-Resumable: 1.0.0`, `Upload-Offset` and
`Content-Type: application/offset+octet-stream` appends a chunk and answers `204` with the new `Upload-Offset`; chunks
follow Cloudflare Stream's rules (every chunk but the last at least 5 MiB, a multiple of 256 KiB, all the same size);
the last byte starts processing and spends the token. Both need the session and `content.author` (`PATCH` also the
CSRF token); they are hidden from the OpenAPI document and answer `no-store`. Errors: `404 content.video.not_found`
for an unknown, expired or used token; `409 content.video.upload_offset_mismatch` when `Upload-Offset` is not the
received length; `400 content.video.invalid_upload_chunk` for a missing tus header, a wrong content type, a chunk
against the rules or past the declared length. The token never reaches a log or an error response: the route value is marked `[SensitiveRouteValue]`, so the request path reads `.../fake/redacted-token` from the start of the pipeline (request log, CSRF/Origin and exception logs, ProblemDetails `instance`), and a Serilog enricher removes it from every log property of the request (the hosting scope's `RequestPath` included), also while an unhandled exception is handled (the exception handler clears the endpoint and route values, so the enricher reads the failed endpoint from `IExceptionHandlerFeature`). With no provider configured (the default), uploads answer `503 content.video.provider_unavailable`. **Cloudflare
Stream (L3.2a B1, not deployed):** `Video:Provider` = `CloudflareStream` with `Video:CloudflareStream:AccountId`,
`CustomerCode`, `ApiToken` (a secret: environment variable or user-secrets only) and `UploadLifetimeSeconds`
(300–21,600, default 3,600), validated at startup. The upload address is Cloudflare's absolute `https` tus address; the
staff preview is `https://customer-<CODE>.cloudflarestream.com/<TOKEN>/iframe` (a signed, short-lived credential);
every unexpected provider answer is `503 content.video.provider_unavailable`. The frontend CSP does not yet allow
Cloudflare's upload host (pending a real non-production upload; `docs/modules/content-governance.md` §15.10). **Students** (L3.2b-1): published video
lessons are listed and read under `/api/v1/me/content` (title and description, never the video's ids) and played
through `POST /api/v1/me/content/items/{itemId}/video-playback` (below, "Student published content").

### Student published content (C.2, Student role only)

Two independent checks (BV-4): approved class access (with an active account and a confirmed email), then a
subscription entitlement for the text. A free preview (`content.preview`) opens only that item's published text,
never its files and never other items. Subscriptions do not exist yet (milestone D): the entitlement check is
fail-closed (`ISubscriptionEntitlements` grants nothing), so every non-preview item is `Locked`. Text is in the
interface language, else the platform default, else the first available (`isFallback`). `no-store`.

| Method | Path | Auth | Response | Purpose |
|---|---|---|---|---|
| GET | `/api/v1/me/content?anchorKind=&anchorId=&page=&pageSize=` | session, `StudentOnly` | `PagedResponse<StudentContentItemResponse>` | The Active items with a Published version on one visible anchor of an approved class, in the authors' order (L2.1; then oldest first): `id`, `contentType`, `anchorKind`, `anchorId`, `access` (`Preview`, `Subscribed`, `Locked`), `kind` (L2.1) and `text` (`title`, `language`, `isFallback`); never a body. An anchor that is missing, hidden or outside the Student's classes: `404 content.anchor.not_found` |
| GET | `/api/v1/me/content/items/{itemId}` | session, `StudentOnly` | `StudentContentItemDetailResponse` | The published text of a readable item (`title`, `body`, `language`, `isFallback`, `classId`, `publishedAt`, `access`, `kind`). L2.1: `files` lists the published version's files (`id`, `type`, `fileName`, `sizeBytes`) only when `access` is `Subscribed`; a free preview always gets an empty list (OB-7). A locked item: `403 content.subscription_required` (OB-7, no partial content). Missing, unpublished, withdrawn, archived, hidden or outside the Student's classes: `404 content.item.not_found` |
| GET | `/api/v1/me/content/items/{itemId}/files/{assetId}` | session, `StudentOnly` | the file (attachment) | L2.1. A file of the item's **published** version only, checked in this order: approved class access and a readable published item (`404 content.item.not_found`), an active entitlement — a free preview never opens files (`403 content.subscription_required`), the file belongs to the published version (`404 content.asset.not_found`; files of other versions are never served), the store (`503 content.asset.storage_unavailable`). Streamed with `nosniff`, `Content-Security-Policy: default-src 'none'; sandbox`, `Content-Disposition: attachment`, `no-store`, no range requests |
| POST | `/api/v1/me/content/items/{itemId}/video-playback` | session, CSRF, `StudentOnly` | `StudentVideoPlaybackResponse` (`provider`, `url`, `expiresAt`) | L3.2b-1. A short-lived address (10 minutes, P2) to watch the **published** version's video, opened by the browser in a new tab, never embedded (P3). Checked in this order: approved class access and a readable published **video** lesson (`404 content.item.not_found`; a text note too), an active entitlement — a free preview never unlocks a video (P4, OB-7 (b); `403 content.subscription_required`), the published version's video is Ready (`422 content.video.playback_not_ready`), the provider (`503 content.video.provider_unavailable`; none configured, or no answer in time). Over 20 requests per Student or 5 per Student and lesson in a minute (every request counts): `429 rate_limit.exceeded` with `Retry-After`. Both limits are counted in memory **per API instance** (as every existing limit), not across instances: with several instances each would allow the limits. The first violation of each rule in a window is audited (`content.video_playback_rate_limited`, Failure, `rule` only). Each issued address is audited (`content.video_playback_issued`: Student, item, time, outcome; never the address). `Cache-Control: no-store`; the address never reaches a log, an audit row or the database. With the fake provider (`Fake`, Development and tests) the address is a placeholder that plays nothing |

### MCQ questions (L4, admin only)

A question is a content item (`contentType: "McqQuestion"`) with the C0 workflow (Draft → Submitted → Published,
reviewer ≠ author, withdraw, restore, new versions). The translation `title` is the admin label and `body` the stem;
each version carries `question` (`difficulty` `Easy|Medium|Hard`, `tags`, 2–8 `options` with `isCorrect` (one or
several correct), `explanations`). Only Draft rows change (database triggers). Correcting a key means a new version;
historical attempts are never re-graded. Questions are never previews and have no files (`422
content.preview.not_supported`, `422 content.item.wrong_content_type`). Submitting needs every option in the platform
default language (`422 content.question.incomplete`). `GET /api/v1/content/items?contentType=` filters by type.

| Method | Path | Auth | Response | Purpose |
|---|---|---|---|---|
| POST | `/api/v1/content/questions` | `content.author` | `201 ContentItemDetailResponse` | A new question with its first Draft (`anchorKind`, `anchorId`, `translations`, `difficulty`, `tags`, `options`, `explanations`) |
| PUT | `/api/v1/content/questions/{itemId}/versions/{versionId}` | `content.author`, author only | `ContentItemDetailResponse` | Replaces the whole question of the caller's Draft (`version` token) |
| GET | `/api/v1/content/questions/{itemId}/duplicates` | any content permission | `QuestionDuplicateResponse[]` | OB-41: other questions of the class whose stem is exactly the same normalized text (NFC, case, whitespace). A warning only; nothing is merged |

### CQs (L6.2, admin only)

A CQ (creative question) is a content item (`contentType: "CqQuestion"`) with the same C0 workflow as an MCQ. The
translation `title` is the admin label and `body` the stimulus. Each version carries `cqQuestion` (`difficulty`,
`tags`, `totalMarks`, 1–10 `parts`, each with `position`, `marks` (whole, 1–20), `prompts` (up to 2,000 characters),
`modelAnswers` (up to 10,000) and optional `markingGuides` (up to 5,000)); MCQ versions carry `cqQuestion: null` and CQ
versions `question: null`. A Draft may lack model answers; submitting needs a prompt and a model answer for every part
in the platform default language (`422 content.cq_question.incomplete`). CQs are never previews, have no files and no
duplicate warning (`422 content.preview.not_supported`, `422 content.item.wrong_content_type`), and never appear in
Student content responses or practice quizzes; since L6.3 they can be timed-test questions (below). Unknown fields are
refused (`400`).

| Method | Path | Auth | Response | Purpose |
|---|---|---|---|---|
| POST | `/api/v1/content/cq-questions` | `content.author` | `201 ContentItemDetailResponse` | A new CQ with its first Draft (`anchorKind`, `anchorId`, `translations`, `difficulty`, `tags`, `parts`) |
| PUT | `/api/v1/content/cq-questions/{itemId}/versions/{versionId}` | `content.author`, author only | `ContentItemDetailResponse` | Replaces the whole CQ of the caller's Draft (`version` token) |

### Practice quizzes (L5)

Admin (class-scoped; outside the scope `404`): `quiz.manage` writes; `content.preview` sets the free-preview
designation; reads need either. Status `Draft → Published ⇄ Draft`, any → `Archived` (final). Texts and rules change
only in Draft. Publishing needs a visible anchor, a title in the platform default language and enough published
questions for the rules (`422 assessment.quiz.not_enough_questions`); each rule reports `available`.

| Method | Path | Auth | Response | Purpose |
|---|---|---|---|---|
| GET | `/api/v1/quizzes?anchorKind=&anchorId=&page=&pageSize=` | `quiz.manage` or `content.preview` | `PagedResponse<QuizResponse>` | The quizzes of one anchor, newest first |
| GET | `/api/v1/quizzes/{quizId}` | `quiz.manage` or `content.preview` | `QuizResponse` | One quiz with its rules and `available` counts |
| POST | `/api/v1/quizzes` | `quiz.manage` | `201 QuizResponse` | A Draft quiz: `anchorKind`, `anchorId`, `translations` (`title`, `description`), `rules` (1–10; `difficulty` or null for any; 1–50 each; ≤ 100 in all) |
| PUT | `/api/v1/quizzes/{quizId}` | `quiz.manage` | `QuizResponse` | Replaces the texts and rules of a Draft (`version`); only its author (`403 assessment.quiz.author_only`) |
| POST | `/api/v1/quizzes/{quizId}/publish` | `quiz.manage` | `QuizResponse` | The review step (`version`): another administrator, never the quiz's author, SuperAdmin included (`422 assessment.quiz.self_publish_forbidden`); records `publishedBy`, which unpublish and archive clear (a republish needs a reviewer again) |
| POST | `/api/v1/quizzes/{quizId}/unpublish` \| `/archive` | `quiz.manage` | `QuizResponse` | Lifecycle (`version`); unpublishing clears the preview |
| PUT | `/api/v1/quizzes/{quizId}/preview` | `content.preview` | `QuizResponse` | Sets or clears the free preview of a Published quiz (`preview`, `version`) |

Student (`StudentOnly`; the C.2 rules: approved class first, then a free preview or an entitlement, else `403
content.subscription_required`; until milestone D every non-preview quiz is `Locked`):

| Method | Path | Response | Purpose |
|---|---|---|---|
| GET | `/api/v1/me/quizzes?anchorKind=&anchorId=&page=&pageSize=` | `PagedResponse<StudentQuizResponse>` | Published quizzes of one visible anchor: `access`, title, `questionCount`, `inProgressAttemptId`, `lastResult` |
| POST | `/api/v1/me/quizzes/{quizId}/attempts` | `StudentQuizAttemptResponse` | Starts an attempt (a random selection from the published pool at or below the anchor, random question and option order, the exact versions pinned), or answers the one already in progress |
| GET | `/api/v1/me/quiz-attempts/{attemptId}` | `StudentQuizAttemptResponse` | The Student's own attempt. In progress: stems and options only (`selectMultiple`), never the key or explanations. Submitted: selections, `isCorrect`, `correctOptionIds`, `explanation`, `correctCount` |
| POST | `/api/v1/me/quiz-attempts/{attemptId}/submit` | `StudentQuizAttemptResponse` | All answers at once (`answers`: `position`, `optionIds`); graded on the server once and final. Again: `409 assessment.attempt.already_submitted`; an answer that does not fit: `400 assessment.attempt.invalid_answer` |

Quiz error codes: `assessment.quiz.not_found` (404), `.not_editable`, `.invalid_transition`, `.not_enough_questions`,
`.title_required_language`, `.archived`, `.preview_not_published` (422), `.version_conflict` (409);
`assessment.attempt.not_found` (404), `.already_submitted` (409), `.invalid_answer` (400), `.questions_changed` (409).

### Timed tests (L6.1)

Owner decisions of 2026-12-15:
- **Questions:** a fixed set, pinned at publication.
- **Order:** each Student gets their own random question and option order.
- **Time:** the server's clock decides. The deadline is `min(start + durationMinutes, closesAt)`, with no grace period.
- **Attempts:** `maxAttempts` per Student (1–10, default 1).
- **Results:** the score, key and explanations are released only once the window has closed (`now ≥ closesAt`).
- **Marking:** 1 mark per question, all-or-nothing, no negative marking.

All instants are UTC; the interface shows them in the viewer's labelled time zone.

**Admin.** Class-scoped (outside the scope `404`). `exam.manage` writes and reserves questions; `content.preview` sets the free-preview
designation; reads need either. Status `Draft → Published ⇄ Draft`, any → `Archived` (final). Only the author edits a
Draft (`403 assessment.test.author_only`); another `exam.manage` holder publishes, never the author, SuperAdmin included
(`422 assessment.test.self_publish_forbidden`).

Publishing checks, in this order:
- a visible anchor;
- a title in the platform default language;
- a window that has not closed (`window_passed`);
- every question published at or below the anchor (`question_unavailable`);
- every question reserved (`question_not_reserved`).

It then pins each question's exact `(item_id, version_id)`. Unpublish only while `attemptCount` is 0 (`has_attempts`).
A reserved question is never offered in practice quizzes; a release is refused while a published test whose window has
not closed uses it (`422 assessment.reservation.in_use`).

| Method | Path | Auth | Response | Purpose |
|---|---|---|---|---|
| GET | `/api/v1/tests?anchorKind=&anchorId=&page=&pageSize=` | `exam.manage` or `content.preview` | `PagedResponse<TestResponse>` | The tests of one anchor, newest first: schedule, questions (`versionId` pinned once published, current `publishedVersionId`, `isReserved`), `attemptCount`, `createdBy`, `publishedBy` |
| GET | `/api/v1/tests/{testId}` | `exam.manage` or `content.preview` | `TestResponse` | One test |
| GET | `/api/v1/tests/question-candidates?anchorKind=&anchorId=` | `exam.manage` | `TestQuestionCandidateResponse[]` | Published MCQ questions at or below the anchor (`itemId`, the `versionId` a publication would pin now, `isReserved`) |
| POST | `/api/v1/tests` | `exam.manage` | `201 TestResponse` | A Draft: `anchorKind`, `anchorId`, `translations`, `durationMinutes` (1–600), `opensAt` < `closesAt`, `maxAttempts` (1–10), `questionItemIds` (1–100, distinct, in order) |
| PUT | `/api/v1/tests/{testId}` | `exam.manage`, author only | `TestResponse` | Replaces a Draft (same fields, `version`) |
| POST | `/api/v1/tests/{testId}/publish` \| `/unpublish` \| `/archive` | `exam.manage` | `TestResponse` | Lifecycle (`version`) |
| PUT | `/api/v1/tests/{testId}/preview` | `content.preview` | `TestResponse` | Sets or clears the free preview of a Published test (`preview`, `version`) |
| PUT | `/api/v1/tests/question-reservations/{itemId}` | `exam.manage` | `QuestionReservationResponse` | Reserves (`reserved: true`) or releases a question; the same value again changes nothing |

**Student.** `StudentOnly`. The C.2 rules apply: approved class access first, then a free preview or an entitlement,
else `403 content.subscription_required`. Until milestone D every non-preview test is `Locked`. Each response carries
`serverNow`; the countdown is display-only.

| Method | Path | Response | Purpose |
|---|---|---|---|
| GET | `/api/v1/me/tests?anchorKind=&anchorId=&page=&pageSize=` | `PagedResponse<StudentTestResponse>` | Published tests of one visible anchor: `access`, `state` (`Upcoming`/`Open`/`Closed`), window, `attemptsUsed`, `inProgressAttemptId`, `resultsReleased`, `lastResult` (only once released) |
| GET | `/api/v1/me/tests/upcoming?page=&pageSize=` | `PagedResponse<StudentTestResponse>` | L9a: the tests of **every** approved class that the anchor list above would show (Published, anchor visible now) and that are open now or open within the next 14 days, by opening time (then id). Same response, `access` (`Locked` without an entitlement unless a free preview) and results rule; never a question. See "Student tools (L9a)" |
| POST | `/api/v1/me/tests/{testId}/attempts` | `StudentTestAttemptResponse` | Starts an attempt (`422 .not_open`, `.closed`, `.attempt_limit_reached`; `409 .questions_changed` when a pinned version is no longer the published one), or answers the one in progress |
| GET | `/api/v1/me/test-attempts/{attemptId}` | `StudentTestAttemptResponse` | The Student's own attempt; past its deadline it is first finished as `Expired` with its saved answers. In progress: stems, options and own selections. Finished before release: no questions and no score |
| PUT | `/api/v1/me/test-attempts/{attemptId}/answers/{position}` | `StudentTestAttemptResponse` | Saves (replaces) one selection (`optionIds`; empty clears). At or after the deadline: `409 assessment.test_attempt.finished` |
| POST | `/api/v1/me/test-attempts/{attemptId}/submit` | `StudentTestAttemptResponse` | Finishes with the saved answers (`Submitted`, or `Expired` past the deadline); again: `409 .finished` |

Test error codes:
- `assessment.test.not_found` and `assessment.test_attempt.not_found` (404);
- `assessment.test.author_only` (403);
- `assessment.test.version_conflict`, `.questions_changed` and `assessment.test_attempt.finished` (409);
- `assessment.test_attempt.invalid_answer` (400);
- `assessment.reservation.not_a_question` and `.in_use` (422);
- every other `assessment.test.*` code (422).

Audit:
- `assessment.test_created|updated|published|unpublished|archived|preview_set|preview_cleared`;
- `assessment.question_reserved|released`;
- `assessment.test_attempt_started|submitted|expired`.

### CQ answering, grading and release (L6.3)

Owner decisions L6-D12, L6-D13 and L6-D16 to L6-D20 (`docs/modules/content-governance.md` §12).
- **Tests:** a timed test may mix MCQs and CQs. Only MCQs are reserved. `TestResponse` adds `hasCqQuestions`,
  `resultsReleasedAt` and each question's `contentType`; candidates include CQs.
- **Results:** a test with CQs is released only explicitly. MCQ-only tests keep the L6.1 release.
- **Students:** attempt questions carry `contentType` and, for CQs, `cqParts` (`partId`, `position`, `maxMarks`, `prompt`,
  own `answer`). After the release, each part also carries the awarded `marks`, the grader's `comment` and the
  `modelAnswer`, never the marking guide. Results report `mcqQuestionCount`/`correctCount` and `cqMarks`/`cqMaxMarks`
  separately, with no combined score.
- **Answer saves (MCQ and CQ):** share a per-user limit (`429 rate_limit.exceeded` with `Retry-After`). Request bodies
  are capped at 16 KB (MCQ) and 64 KB (CQ): larger bodies, with or without `Content-Length`, get
  `413 request.too_large` before anything is stored.

| Method | Path | Auth | Response | Purpose |
|---|---|---|---|---|
| PUT | `/api/v1/me/test-attempts/{attemptId}/cq-answers/{position}/parts/{partId}` | `StudentOnly` | `StudentTestAttemptResponse` | Saves (replaces) one plain-text answer (`text`, at most 5,000 characters after NFC; empty clears) while the attempt is in progress |
| POST | `/api/v1/tests/{testId}/release-results` | `exam.manage` | `TestResponse` | Releases a CQ test's results (`version`), once the window has closed, no attempt is in progress and every CQ answer is graded |
| GET | `/api/v1/tests/{testId}/grading` | `exam.grade` or `exam.manage` | `TestGradingResponse` | The blind grading queue: finished attempts with CQs, without Student identity (`isAssigned`, `isAssignedToMe`, `gradedCount`/`partCount`, `marks`/`maxMarks`), `ungradedPartCount`, `canRelease`, `resultsReleasedAt` |
| GET | `/api/v1/grading/attempts/{attemptId}` | `exam.grade` | `GradingAttemptResponse` | One attempt's CQ answers with prompts, model answers and marking guides; no Student identity |
| POST | `/api/v1/grading/attempts/{attemptId}/claim` | `exam.grade` | `GradingAttemptResponse` | Assigns the caller as the attempt's grader (no body; again by the same grader changes nothing) |
| POST | `/api/v1/grading/attempts/{attemptId}/unassign` | the grader, or `exam.manage` | `TestGradingResponse` | Removes the grader until the release (no body) |
| PUT | `/api/v1/grading/attempts/{attemptId}/parts/{partId}` | `exam.grade`, assigned grader | `GradingAttemptResponse` | Grades or regrades one part (`marks` 0–part marks, whole; optional `comment`, at most 2,000 characters) |

Every grading endpoint is class-scoped (`404` outside the scope).

L6.3 error codes:
- `assessment.test_attempt.invalid_cq_answer` and `assessment.grading.invalid_grade` (400);
- `assessment.grading.not_assigned` (403);
- `assessment.grading.already_assigned` and `assessment.test.already_released` (409);
- the rest are 422:
  - `assessment.grading.attempt_not_finished`, `.no_cq`, `.own_cq` and `.released`;
  - `assessment.test.release_not_needed`, `.release_window_open` and `.release_ungraded`.

Audit actions (no answer or comment text):
- `assessment.test_attempt_grader_assigned|unassigned`;
- `assessment.cq_part_graded`;
- `assessment.test_results_released`.

### Student results and progress (L7a)

Owner decisions D1–D6 of 2026-12-20 (`docs/modules/content-governance.md` §17). Read-only, `StudentOnly`, always
`Cache-Control: no-store`. The Student is the session's user, and every read covers only the Student's **current**
approved classes, resolved on every request. A class outside them is `404 academic.class.not_found`, and a revoked
class's progress and history disappear. No subscription entitlement is needed (D5); the attempt pages keep their own
checks.

- **Scope (D1):** practice quizzes and tests only. There is no lesson-reading or video-watching tracking.
- **Latest attempt (D2):** the latest submitted quiz attempt and the latest finished (submitted or expired) test attempt
  count. Every attempt stays in the history. Attempts past their deadline are finished (audited) before the read.
- **Release gating:** a test's numbers appear only once its results are released. An MCQ-only test is released when its
  window closes; a test with CQs only by the explicit release.
- **MCQ and CQ apart (D3):** `mcqCorrectCount`/`mcqQuestionCount` and `cqMarks`/`cqMaxMarks` are separate. There is no
  combined score.
- **Raw counts (D4):** no percentages, labels or thresholds; the frontend computes coverage and accuracy.
- **Coverage:** only Published items on a visible anchor count. Visible means Published, an Active edition and a
  translation in the Student's chain, for the anchor and each ancestor. A test counts once its window has opened.
  Totals roll up subtopic → topic → chapter → subject → class; class-anchored items count for the class only.
- **Never included:** question text, options, answer keys, explanations, model answers, grader comments or the
  Student's answers.

`StudentProgressTotals` = `practice` { `available`, `attempted`, `correctCount`, `questionCount` } and `tests`
{ `available`, `attempted`, `awaitingResults`, `mcqCorrectCount`, `mcqQuestionCount`, `cqMarks`, `cqMaxMarks` }.

| Method | Path | Auth | Response | Purpose |
|---|---|---|---|---|
| GET | `/api/v1/me/progress` | `StudentOnly` | `StudentProgressSummaryResponse` | `classes`: each approved class (`classId`, `grade`, `totals`) in grade order; none: an empty list |
| GET | `/api/v1/me/progress/classes/{classId}` | `StudentOnly` | `StudentClassProgressResponse` | An approved class's `totals` and its visible `subjects` → `chapters` → `topics` in display order, each with `text` (fallback-aware) and `totals` |
| GET | `/api/v1/me/attempts` | `StudentOnly` | `PagedResponse<StudentAttemptHistoryItemResponse>` | The Student's attempts, newest first (fixed order, no `sort`). Filters: `kind` (`Quiz` or `Test`, exact), `classId` (an approved class) |

A history item has:
- `kind`, `attemptId`, `activityId` and `classId`;
- `title`, `language` and `isFallback`;
- `status` (`InProgress`, `Submitted` or `Expired`), `attemptNumber` (tests only) and `questionCount`;
- `startedAt` and `finishedAt`;
- `resultsAvailable`. Only when it is true do `correctCount` and `mcqQuestionCount` have values. For a test with CQs,
  `cqMarks` and `cqMaxMarks` have values too.

Validation (`400 validation.failed`): `kind` other than `Quiz`/`Test`, `classId` empty, `page` outside 1–100,000,
`pageSize` outside 1–100.

### Student mistakes and revision practice (L8a)

Owner decisions 1–9 of 2026-12-20 (`docs/modules/content-governance.md` §18). `StudentOnly`, always
`Cache-Control: no-store`. The Student is the session's user, and every request covers only the Student's **current**
approved classes, resolved on every request. A class outside them is `404 academic.class.not_found`; a revoked class's
mistakes and revisions disappear (nothing is deleted).

- **What a mistake is (decisions 1, 2, 9):** a wrong (or unanswered) MCQ answer in a submitted practice quiz, a finished
  test, or a submitted revision, tracked per question **version**. There is one mistake per version, however often it
  was answered wrongly (`wrongCount`). CQs never count.
- **Resolved (decision 3):** when the latest eligible answer of that version is correct; `resolvedAt` is the first
  correct answer after the latest wrong one. A later wrong answer opens it again (still one mistake).
- **Tests (decision 4):** a test's answers count only once its results are released (an MCQ-only test when its window
  closes; a test with CQs by the explicit release). Before that, nothing of the test appears.
- **Revision (decisions 5, 6, 7):** `revision` on an open mistake is `Available`, `Locked` (no subscription and not met
  in a current free preview), `Updated` (a newer version is published; the old one cannot be practised) or
  `Unavailable` (not in the class's practice pool, e.g. reserved for tests or hidden); `null` when resolved. A revision
  attempt draws a random selection of the `Available` mistakes, shuffles the options, and is graded on submission
  like a practice quiz. Its answers feed the mistakes. No spaced scheduling (decision 8).
- **Never in the log:** options, keys, explanations or the Student's answers. A revision attempt sends the key and the
  explanations only once submitted.

| Method | Path | Auth | Response | Purpose |
|---|---|---|---|---|
| GET | `/api/v1/me/mistakes/summary` | `StudentOnly` | `StudentMistakeSummaryResponse` | `classes`: each approved class (`classId`, `grade`, `open`, `resolved`, `revisable`, `inProgressRevisionAttemptId`) in grade order |
| GET | `/api/v1/me/mistakes` | `StudentOnly` | `PagedResponse<StudentMistakeResponse>` | One class's mistakes, latest wrong answer first (fixed order, no `sort`). Query: `classId` (required, an approved class), `status` (`Open` or `Resolved`, exact) |
| POST | `/api/v1/me/revision-attempts` | `StudentOnly` | `StudentRevisionAttemptResponse` (200) | Body `{ "classId", "questionCount" }` (1–50, no other fields). Starts a revision, or answers the one already in progress in that class |
| GET | `/api/v1/me/revision-attempts/{attemptId}` | `StudentOnly` | `StudentRevisionAttemptResponse` | The Student's own revision attempt |
| POST | `/api/v1/me/revision-attempts/{attemptId}/submit` | `StudentOnly` | `StudentRevisionAttemptResponse` | Body `SubmitQuizAttemptRequest` (`answers`: `position`, `optionIds`); graded once |

A mistake has `versionId`, `itemId`, `classId`, `status`, `wrongCount`, `firstWrongAt`, `lastWrongAt`, `resolvedAt`,
`stem`, `language`, `isFallback` (fallback-aware question text), `revision`, and `lastWrongKind` (`Quiz`, `Test` or
`Revision`) with `lastWrongAttemptId`. A revision attempt has `id`, `classId`, `grade`, `status` (`InProgress` or
`Submitted`), `startedAt`, `submittedAt`, `questionCount`, `correctCount` and `questions` (the practice-quiz question
shape).

Access: the log needs only the approved class (the Student's own results). Starting a revision, or reading or
submitting one in progress, also needs an active subscription entitlement for the class, unless every question comes
from a current free preview (`403 content.subscription_required`). A submitted revision needs only the approved class.

Errors: `assessment.revision.no_questions` (422, nothing can be practised now), `assessment.revision.not_found` (404,
not the Student's own or the class is no longer approved), `assessment.revision.already_submitted` (409),
`assessment.revision.invalid_answer` (400), `assessment.revision.questions_changed` (409, a question changed while
starting; try again). Validation (`400 validation.failed`): `classId` missing or empty, `status` other than
`Open`/`Resolved`, `page` outside 1–100,000, `pageSize` outside 1–100, `questionCount` outside 1–50, unknown body fields.

Authentication and authorization error codes: `auth.unauthenticated` (401), `auth.forbidden` (403, wrong role or missing permission), `auth.invalid_credentials` (401), `auth.session_invalid` (401), `auth.refresh_in_progress` (409), `auth.csrf_invalid` (403), `auth.origin_invalid` (403), `rate_limit.exceeded` (429), `server.unavailable` (503, sessions cannot be checked).

Account-token and invitation error codes (S1.4): `auth.token_invalid` (400, every unusable reset or invitation link: unknown, expired, used, superseded, other purpose, or an account that can no longer use it), `auth.email_unavailable` (503, email delivery is not configured; returned for every request), `identity.account.email_taken` (409), `identity.invitation.type_forbidden` (403), `identity.invitation.not_found` (404). Sessions and password (S1.6): `auth.session_not_found` (404), `auth.password_incorrect` (400; the same answer for a wrong password and a locked-out account). User management (S1.5): `identity.user.not_found` (404), `identity.user.self_change_forbidden` (422), `identity.user.last_superadmin` (422), `identity.user.superadmin_protected` (422), `identity.user.unblock_forbidden` (403). A password rejected by the policy is `400 validation.failed` with the message on `newPassword` / `password`. Full behavior: [security-zone.md §5.8](../modules/security-zone.md#58-as-implemented-in-s14cs14e-account-tokens-email-password-reset-invitations).

### Student tools: bookmarks and notes (L9a)

Owner decisions of 2026-12-22 (`docs/modules/student-tools.md`). `StudentOnly` (staff `403`, anonymous `401`), always
`Cache-Control: no-store` (successes and errors). The Student is the session's user; every request covers only the
Student's **current** approved classes, resolved on every request. A bookmark or note never grants anything: opening its
target keeps every access check of the target's own page.

- **Targets and states:** a bookmark targets a lesson (`lessons`: a TextNote or Video item), a practice quiz (`quizzes`)
  or a test (`tests`); a note targets a lesson. A target's `state` now: `Available`, `Locked` (visible, needs a
  subscription for its class; a video lesson is never a free preview) or `Unavailable` (withdrawn, archived, unpublished,
  below a hidden anchor, or outside the approved classes). An `Unavailable` target keeps its bookmark or note, but its
  `title`, `language`, `isFallback`, `subjectId` and `lessonKind` are `null`.
- **Writes need the target visible in an approved class now** (a Locked one too); otherwise the target page's own
  not-found error: `404 content.item.not_found`, `assessment.quiz.not_found` or `assessment.test.not_found`.
- **Limits:** at most 1,000 bookmarks and 1,000 notes per Student, held under concurrency (a per-Student lock, checked
  again by the database): `422 student_tools.bookmark.limit_reached` / `student_tools.note.limit_reached`.
- **Notes:** plain text (never rendered as Markdown or HTML), trimmed and NFC-normalized, 1–5,000 characters (UTF-16
  code units), no NUL, no unpaired surrogate; one note per Student and lesson; optimistic concurrency by `version`
  (1 on creation, +1 on every change). The text is never written to logs, audit records or error responses
  (validation errors name the field only). There is no staff endpoint.

| Method | Path | Auth | Response | Purpose |
|---|---|---|---|---|
| GET | `/api/v1/me/bookmarks?classId=&kind=&page=&pageSize=` | `StudentOnly` | `PagedResponse<StudentBookmarkResponse>` | The Student's bookmarks, newest first (fixed order). `classId` optional (an approved class, else `404 academic.class.not_found`); `kind` optional, exactly `Lesson`, `Quiz` or `Test`. Without `classId` the list holds **every** bookmark the Student owns: one whose class is no longer approved is a bare placeholder (`state` `Unavailable`; `targetId`, `classId`, `grade` and every content field `null`; the target is never read), so it can be removed by id |
| GET | `/api/v1/me/bookmarks/{kind}/{targetId}` | `StudentOnly` | `StudentBookmarkStatusResponse` | `{ bookmarked, bookmarkId, createdAt }` (`kind` is `lessons`, `quizzes` or `tests`, in any letter case, as on PUT and DELETE; another segment is `404`) |
| PUT | `/api/v1/me/bookmarks/{kind}/{targetId}` | `StudentOnly`, CSRF | `StudentBookmarkResponse` (200) | Adds the bookmark, or answers the existing one (idempotent, also at the limit). No body |
| DELETE | `/api/v1/me/bookmarks/{kind}/{targetId}` | `StudentOnly`, CSRF | `204` | Removes it; nothing to remove is `204` too; a bookmark of a class no longer approved is the target's `404` (kept) |
| DELETE | `/api/v1/me/bookmarks/{bookmarkId}` | `StudentOnly`, CSRF | `204` (`no-store`) | Removes the Student's **own** bookmark by its id, whatever its class or target state (the cleanup of placeholders). Deletes only `WHERE id AND student_id` from the session; never reads the target or the class; always `204`, so another Student's id or an unknown id reveals nothing and changes nothing |
| GET | `/api/v1/me/notes?classId=&page=&pageSize=` | `StudentOnly` | `PagedResponse<StudentNoteResponse>` | The Student's notes, last changed first. `classId` optional (an approved class, else `404 academic.class.not_found`). Without `classId` the list holds **every** note the Student owns: one whose class is no longer approved is a bare placeholder (`lessonState` `Unavailable`; `itemId`, `classId`, `grade`, `body`, `version` and every lesson field `null`; the lesson is never read), so it can be deleted by id |
| GET | `/api/v1/me/notes/{itemId}` | `StudentOnly` | `StudentNoteResponse` (200) or `204` | The note on the lesson; `204` (no body) when there is none the Student may read (none, or its class is no longer approved). Only the Student's own notes are consulted, so the answer says nothing about the lesson; a `204` keeps lesson pages free of failed-request errors |
| PUT | `/api/v1/me/notes/{itemId}` | `StudentOnly`, CSRF (64 KB body) | `StudentNoteResponse` (200) | Body `SaveStudentNoteRequest` `{ "body", "version" }` (no other fields). `version` null creates (`409 student_tools.note.version_conflict` if one exists); otherwise the version last read (`409` when stale, `404 student_tools.note.not_found` when deleted) |
| DELETE | `/api/v1/me/notes/{itemId}` | `StudentOnly`, CSRF | `204` | Deletes the note permanently (`404 student_tools.note.not_found` when none, or when its class is no longer approved) |
| DELETE | `/api/v1/me/notes/by-id/{noteId}` | `StudentOnly`, CSRF | `204` (`no-store`) | Deletes the Student's **own** note by its id, permanently, whatever its class or lesson state (the cleanup of placeholders and of notes on withdrawn lessons). Deletes only `WHERE id AND student_id` from the session; never reads the lesson or the class; always `204`, so another Student's id or an unknown id reveals nothing and changes nothing. Reading and changing a note keep their approved-class rules |

A bookmark has `id`, `kind`, `targetId`, `classId`, `grade`, `state`, `title`, `language`, `isFallback`, `subjectId`
(the target's subject; `null` on a class-level target), `lessonKind` (lessons: `Video` or the TextNote kind) and
`createdAt`. A note has `id`, `itemId`, `classId`, `grade`, `body`, `version`, `createdAt`, `updatedAt`, `lessonState`,
`lessonTitle`, `language`, `isFallback` and `subjectId`. Validation (`400 validation.failed`): `classId` empty, `kind`
not exact, `page` outside 1–100,000, `pageSize` outside 1–100, an empty or too long note, `version` below 1, unknown
body fields. A bookmark's `targetId`, `classId` and `grade`, and a note's `itemId`, `classId`, `grade`, `body` and `version`, are
nullable only for the list placeholders described above. The note
validation message (`errors.body`) is localized in Bangla and English (resource `validation.student_tools.note.invalid`).

### Password reset and invitation bodies (S1.4)

```json
// POST /api/v1/auth/forgot-password  → 202, no body
{ "email": "ada@example.com" }

// POST /api/v1/auth/reset-password  → 204
{ "token": "<from the link fragment #token=…>", "newPassword": "…" }

// POST /api/v1/auth/accept-invitation  → 204
{ "token": "<from the link fragment #token=…>", "password": "…" }

// POST /api/v1/users/invitations  → 201 (resend: 202, same body)
{ "email": "teacher@example.com", "fullName": "Teacher One", "preferredLanguage": "bn", "type": "AcademicAdmin" }
{
  "userId": "0193…",
  "email": "teacher@example.com",
  "fullName": "Teacher One",
  "role": "AcademicAdmin",
  "preferredLanguage": "bn",
  "invitationExpiresAt": "2026-11-13T09:00:00+00:00",
  "emailSent": true
}
```

`emailSent` is `false` when the account and link were saved but the email could not be delivered; resend later. Links (`{Frontend:BaseUrl}/{bn|en}/reset-password#token=…`, `…/accept-invitation#token=…`) reach users only by email.

### User management bodies (S1.5)

```json
// GET /api/v1/users?search=teacher&status=Active&sort=fullName&page=1&pageSize=20
{
  "items": [
    {
      "id": "0193…", "email": "teacher@example.com", "fullName": "Teacher One", "role": "AcademicAdmin",
      "status": "Active", "suspendedUntil": null, "emailConfirmed": true, "invitationPending": false,
      "lastLoginAt": "2026-11-06T08:00:00+00:00", "createdAt": "2026-11-01T09:00:00+00:00"
    }
  ],
  "page": 1, "pageSize": 20, "totalCount": 1, "totalPages": 1
}

// GET /api/v1/users/{id}: the summary fields plus
{ "statusReason": null, "statusChangedAt": null, "invitationExpiresAt": null, "preferredLanguage": "bn", "lockedOutUntil": null, "createdBy": "0193…" }

// POST /api/v1/users/{id}/status  → 200 UserDetailResponse
{ "status": "Suspended", "reason": "Under review", "suspendedUntil": "2026-11-13T00:00:00+00:00" }
```

`reason` is required (1–500 characters) for `Suspended`, `Blocked` and `Disabled` and cleared for `Active`; `suspendedUntil` is optional, only for `Suspended`, and in the future. Behavior: [security-zone.md §5.9](../modules/security-zone.md#59-as-implemented-in-s15-user-management-list-details-status).

### Role and permission bodies (S2.1c)

```json
// GET /api/v1/roles
[
  { "id": "00000000-0000-7000-8000-000000000001", "name": "SuperAdmin", "isEditable": false, "permissions": ["users.read", "users.invite", "…"] },
  { "id": "00000000-0000-7000-8000-000000000003", "name": "Marketing", "isEditable": true, "permissions": ["marketing.manage"] }
]

// GET /api/v1/permissions
[ { "id": "00000000-0000-7000-8000-000000000101", "code": "users.read", "group": "users", "isDelegable": true, "delegableTo": ["AcademicAdmin"] } ]

// PUT /api/v1/roles/{id}/permissions  → 200 RoleResponse (the committed set, in catalog order)
// (AcademicAdmin; Marketing may receive only marketing.manage, OB-59)
{ "permissions": ["users.read", "academic.manage"] }
```

Behavior: [security-zone.md §7](../modules/security-zone.md#7-authorization-sz-03-sz-04-sz-05).

### Audit log bodies (S2.3)

```json
// GET /api/v1/audit-logs?action=identity.role_permissions_changed&pageSize=20
{
  "items": [
    { "id": "01a1…", "occurredAt": "2026-11-12T04:49:18.790444+00:00", "action": "identity.role_permissions_changed",
      "outcome": "Success", "actorUserId": "01a1…", "actorRole": "SuperAdmin", "entityType": "role",
      "entityId": "00000000-0000-7000-8000-000000000002" }
  ],
  "nextCursor": null,
  "pageSize": 20
}

// GET /api/v1/audit-logs/{id}: the list fields plus
{ "ipAddress": "127.0.0.1", "userAgent": "Mozilla/5.0 …", "correlationId": "…",
  "changes": { "added": [], "removed": ["users.read"] }, "metadata": { "role": "AcademicAdmin", "traceId": "…" } }
```

The cursor is opaque: never build or change it. Reusing it with other filters, changing it in any way, or using it after 24 hours is `400 audit.cursor_invalid`; start again from the first page. Rows that exist when paging starts are not skipped or repeated. Rows committed later with newer timestamps appear before the first page; a row committed late with an older timestamp may not appear in a paging session that has already passed its position. Behavior: [security-zone.md §9](../modules/security-zone.md#9-audit-write-path-in-s1-viewer-in-sz-07).

### Session and password bodies (S1.6)

```json
// GET /api/v1/me/sessions
[
  {
    "id": "0193…", "createdAt": "2026-11-05T08:00:00+00:00", "lastSeenAt": "2026-11-06T09:40:00+00:00",
    "expiresAt": "2026-11-20T09:40:00+00:00", "ipAddress": "203.0.113.10", "userAgent": "Mozilla/5.0 …", "isCurrent": true
  }
]

// POST /api/v1/me/sessions/revoke-others and POST /api/v1/users/{id}/sessions/revoke
{ "revokedSessions": 2 }

// PUT /api/v1/me/password  → 204 with new lp_at / lp_rt cookies
{ "currentPassword": "…", "newPassword": "…" }
```

Behavior: [security-zone.md §5.10](../modules/security-zone.md#510-as-implemented-in-s16-sessions-and-account-security).

### `LoginRequest` / `MeResponse` / `LanguagePreferenceResponse`

```json
// POST /api/v1/auth/login
{ "email": "ada@example.com", "password": "…" }

// 200 (login) and GET /api/v1/me
{
  "id": "0193…",
  "email": "ada@example.com",
  "fullName": "Ada Lovelace",
  "role": "SuperAdmin",
  "permissions": ["users.read", "users.invite", "users.manage-status", "roles.manage", "sessions.manage", "audit.read", "marketing.manage", "settings.manage"],
  "preferredLanguage": null,
  "effectiveLanguage": "bn",
  "session": { "id": "0193…", "accessTokenExpiresAt": "2026-11-05T09:15:00+00:00" },
  "studentClassAccess": null
}

// A Student (S4.3): the declared class (never an access source), the approved classes it can use now, the primary class
"studentClassAccess": { "declaredClassId": "…1006", "approvedClassIds": ["…1007", "…1009"], "primaryClassId": "…1009" }

// GET /api/v1/users/{id}/class-access and PUT { "classIds": ["…1009", "…1006"] }  →
{ "userId": "0193…", "role": "AcademicAdmin", "classIds": ["…1006", "…1009"], "effectiveClassIds": ["…1006", "…1009"], "student": null }
// A suspended account keeps its stored classes, with "effectiveClassIds": []; a Student adds
// "student": { "declaredClassId": "…1006", "primaryClassId": "…1009" }

// PUT /api/v1/me/language   { "language": "en" }  →
{ "preferredLanguage": "en", "effectiveLanguage": "en" }
```

`permissions` are read from PostgreSQL for the current request (S2.1b): SuperAdmin holds all; AcademicAdmin and Marketing hold the permissions granted to their role (none initially); Student holds none. Sign-in returns the same list. `preferredLanguage` `null` follows the platform default. `studentClassAccess` (S4.3, Students only; sign-in and the second sign-in step return it too) lists only the classes the Student can use now: approved access while the account is active, not deleted and email-verified, otherwise none; the primary class only when it is one of them.

### `HealthReportResponse`

```json
{
  "status": "Healthy",
  "totalDurationMs": 3.9,
  "checks": [
    { "name": "postgres", "status": "Healthy", "durationMs": 3.0 },
    { "name": "redis", "status": "Healthy", "durationMs": 2.0 }
  ]
}
```

`status` is one of `Healthy`, `Degraded`, `Unhealthy`. The report is sanitized: it never contains check
descriptions, exception messages, host names, connection strings or configuration values. Those stay
in the server logs.

### `SystemInfoResponse`

```json
{ "name": "LearningPlatform.API", "version": "1.0.0+<commit>", "serverTimeUtc": "2026-11-03T11:07:54.22+00:00" }
```

### `LocalizationSettingsResponse`

```json
{
  "defaultLanguage": "bn",
  "languages": [
    { "code": "bn", "englishName": "Bangla", "nativeName": "বাংলা" },
    { "code": "en", "englishName": "English", "nativeName": "English" }
  ]
}
```

`defaultLanguage` is the platform setting `localization.default_language` (seeded once from
`Localization:DefaultLanguage`; the cached value is refreshed every 60 seconds by default). The
frontend's language routing reads it.

Business-module endpoints are documented here as their modules are built.
