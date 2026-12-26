-- =====================================================================================================================
-- LearningPlatform: the API's application-schema grants (M1, least privilege)
-- =====================================================================================================================
--
-- STATUS: PROPOSED / NOT APPROVED FOR DEPLOYMENT.
-- Not executed against any real environment: not the Development database, not staging, not production (D-11). It
-- runs only inside disposable Testcontainers databases. Applying it anywhere else needs a separate, explicit owner
-- approval (M2 / Deployment Readiness). Passing tests do not make it final.
--
-- Scope: lp_api, the identity of the API's RUNTIME (HTTP requests and the hosted services the API starts). Not in
-- scope (decision D6): the SuperAdmin bootstrap and the two-factor reset command-line tools. They are operator
-- operations and need their own, narrowly scoped identity and credential design before they are enabled anywhere.
-- This exclusion is OPERATIONAL ONLY: the tools run inside the API executable with the API's configured connection,
-- and lp_api's grants below are sufficient for the SuperAdmin bootstrap to succeed. This script does not prevent
-- running them as lp_api; database-enforced separation (an operator identity and a guard on identity.users.role_id)
-- is an owner decision and is not implemented here. The Worker's grants are in grant-g1-6-worker.PROPOSED.sql.
--
-- Prerequisites (each is checked; the script refuses, changing nothing, when one is not met):
--   * PostgreSQL 16 or later; run as a SUPERUSER connected to the target database, after the EF Core migrations
--     and provision-g1-s4b-roles.sql. The Hangfire installer and the Worker grants may run before or after it.
--   * Ownership model (proposed, M2): the NOLOGIN role lp_schema_owner owns the eight application schemas and every
--     table below. lp_api owns nothing. Schema changes are made by a separate one-shot deployment identity
--     (lp_migrator, SET ROLE lp_schema_owner), never by the API at runtime.
--
-- OB-61 object tracking: lp_api has NO privilege on content.asset_objects. It calls four SECURITY DEFINER functions
-- (EXECUTE granted explicitly; PUBLIC's EXECUTE on them is revoked by the migration): content.reserve_asset_object,
-- content.quarantine_asset_object, content.retire_unwritten_asset_object and content.complete_asset_object_release. Attaching and releasing happen in the
-- SECURITY DEFINER triggers on content.version_assets, which need no privilege of the caller.
--
-- L3.1 video lessons: lp_api reads and inserts video reservations (content.videos) and version links
-- (content.version_videos; a Draft's link is deleted and inserted again, never updated), and changes a video's status
-- only through the SECURITY DEFINER function content.record_video_status (EXECUTE granted explicitly; PUBLIC's EXECUTE
-- revoked by the migration). It has no UPDATE on either table.
--
-- Every privilege below is one the API's code was shown to use (backend-architecture.md section 8.1.15 names the code
-- paths). Grants are COLUMN-LEVEL: SELECT for every column a statement reads (including WHERE, RETURNING, ON CONFLICT
-- and SET expressions, EXCLUDED references included, and every column of an entity EF Core loads whole), INSERT and
-- UPDATE only for the columns the API writes. The only table-level privilege is DELETE, on exactly twenty-four tables whose
-- rows the API really deletes. No TRUNCATE, REFERENCES, TRIGGER, CREATE, sequence privilege, ownership, grant option
-- or default privilege anywhere: a new table or column is never reachable by the API until it is granted explicitly.
--
-- Row locks: SELECT ... FOR UPDATE / NO KEY UPDATE / SHARE needs UPDATE privilege on the locked table. The API's
-- serialization locks on identity.roles and academic.classes are transaction-scoped ADVISORY locks (decision D2), so
-- lp_api has no UPDATE on either table. Its remaining row locks (identity.users, identity.sessions, content.items, and
-- FOR SHARE in the content triggers on content.items and content.versions) are on tables it updates anyway.
--
-- xmin: EF Core uses the system column xmin as the concurrency token of the academic and content tables; it is read in
-- every entity load, compared in UPDATE/DELETE ... WHERE and read back after writes. It is granted as a column
-- privilege (SELECT (xmin)) like any other column; no table-level SELECT is needed.
--
-- FAIL CLOSED. Before changing anything the script refuses (changing nothing) when it finds any of these; nothing is
-- revoked or repaired automatically:
--   * lp_api or lp_schema_owner missing; lp_api with a privileged attribute; any membership involving lp_api;
--   * any object owned by lp_api: database ownership is checked cluster-wide; schemas, tables and other relations,
--     functions, types and large objects are checked only in the target database (the one the script runs in);
--   * one of the eight schemas or the granted tables missing, or not owned by lp_schema_owner; a granted column missing;
--   * any privilege of lp_api beyond the set below, in any schema including hangfire and public (table-level grants
--     other than the twenty-four DELETEs, sequence privileges and grant options included), any default privilege for lp_api;
--   * any PUBLIC privilege on an application schema (other than schema public's USAGE) or on an application table or
--     column, CREATE on schema public or on the database for PUBLIC;
--   * any SECURITY DEFINER function outside pg_catalog and information_schema other than the fourteen approved functions
--     (the eleven OB-61 object tracking functions, L3.1's content.record_video_status and L3.2a B2's two video status
--     check functions, which only the Worker executes; PUBLIC can EXECUTE functions by default); one of those fourteen
--     missing, not SECURITY DEFINER, not
--     owned by lp_schema_owner, without the exact hardened setting search_path=pg_catalog, pg_temp, or executable by
--     PUBLIC;
--   * any function privilege of lp_api other than EXECUTE (not grantable) on its four OB-61 functions and content.record_video_status;
--   * lp_api unable to EXECUTE content.anchor_class_id (see the known limits).
-- After granting it runs the same checks again and verifies that every privilege below is present.
-- It is idempotent: a second run on a correct state changes nothing.
--
-- Known limits (not changed by this script; see backend-architecture.md section 8.1.15):
--   * PUBLIC keeps PostgreSQL's database defaults CONNECT and TEMPORARY, and EXECUTE on functions (decision D7). The
--     content triggers call content.anchor_class_id through PUBLIC's EXECUTE; if a future, approved policy revokes
--     PUBLIC EXECUTE, lp_api needs an explicit EXECUTE on that function (this script then refuses until it is decided).
--   * Identity secrets (decision D4): ASP.NET Core Identity loads and rewrites the whole user row, so lp_api reads and
--     writes password_hash and security_stamp; it also reads token hashes, the protected two-factor secret
--     (identity.user_tokens.value, two_factor_challenges.pending_secret) and recovery-code hashes, because it issues,
--     verifies and consumes them. These values are never logged.
--   * platform.settings (decision D3): column grants cannot restrict which keys are written; lp_api can update the
--     value of any setting row (it writes only the default-language seed and the cache-generation counter).
--   * identity.student_profiles (decision D5): no INSERT and no UPDATE of declared_class_id; registration (R) adds them.
--   * audit.audit_logs (decision D9): INSERT and SELECT only. A trigger rejects UPDATE and DELETE for everyone; TRUNCATE
--     has no trigger, so the missing TRUNCATE privilege is what stops lp_api.
--   * Sequences: none. The only database-generated key the API writes is platform.data_protection_keys.id, an
--     IDENTITY column; PostgreSQL does not check sequence privileges for identity columns.
-- =====================================================================================================================

\set ON_ERROR_STOP on
SET client_min_messages = warning;

-- One transaction: a refused precheck or a failed verification leaves no grant behind (psql stops at the error and
-- the open transaction is rolled back).
BEGIN;
-- Resolve every unqualified function, operator and type from pg_catalog only, whatever the session's search_path (a
-- hostile schema earlier in the path cannot redirect them). Every relation this script reads is schema-qualified or a
-- CTE; LOCAL ends with the transaction.
SET LOCAL search_path = pg_catalog;

DO $environment$
BEGIN
    IF current_setting('server_version_num')::int < 160000 THEN
        RAISE EXCEPTION 'grant-m1-api: PostgreSQL 16 or later is required; nothing was changed.';
    END IF;
    IF NOT (SELECT rolsuper FROM pg_catalog.pg_roles WHERE rolname = current_user) THEN
        RAISE EXCEPTION 'grant-m1-api: run this script as a superuser (current user %); nothing was changed.', current_user;
    END IF;
END
$environment$;

-- The complete proposed column set, one row per table and privilege (expanded to one row per column below).
CREATE FUNCTION pg_temp.lp_api_expected_groups() RETURNS TABLE (schema_name text, table_name text, privilege text, columns text[])
LANGUAGE sql IMMUTABLE AS $expected$
    VALUES
        -- Data Protection (D7 of S1): the API creates keys (key-ring generation) and reads the whole ring; the
        -- framework's EF Core repository loads whole entities and inserts without the IDENTITY id.
        ('platform', 'data_protection_keys', 'SELECT', ARRAY['id', 'friendly_name', 'xml']),
        ('platform', 'data_protection_keys', 'INSERT', ARRAY['friendly_name', 'xml']),
        -- Localization: the enabled languages; the default-language seed (INSERT ... ON CONFLICT DO NOTHING) and the
        -- cache-generation counter (INSERT ... ON CONFLICT DO UPDATE SET value = EXCLUDED.value, updated_at =
        -- EXCLUDED.updated_at: PostgreSQL requires SELECT on every target column read through EXCLUDED, hence
        -- updated_at). D3: no per-key restriction is possible.
        ('platform', 'languages', 'SELECT', ARRAY['code', 'english_name', 'native_name', 'is_enabled', 'sort_order']),
        ('platform', 'settings', 'SELECT', ARRAY['key', 'value', 'updated_at']),
        ('platform', 'settings', 'INSERT', ARRAY['key', 'value', 'updated_at', 'updated_by']),
        ('platform', 'settings', 'UPDATE', ARRAY['value', 'updated_at', 'updated_by']),

        -- Users: ASP.NET Core Identity loads the whole row and its user store rewrites every column (D4). has_password is
        -- generated (read back after every write, never written); the key id is never updated.
        ('identity', 'users', 'SELECT', ARRAY['id', 'access_failed_count', 'concurrency_stamp', 'created_at', 'created_by',
            'deleted_at', 'deleted_by', 'email', 'email_confirmed', 'full_name', 'has_password', 'is_deleted', 'last_login_at',
            'lockout_enabled', 'lockout_end', 'normalized_email', 'normalized_user_name', 'password_hash', 'phone_number',
            'phone_number_confirmed', 'preferred_language_code', 'role_id', 'security_stamp', 'status', 'status_changed_at',
            'status_reason', 'suspended_until', 'two_factor_enabled', 'two_factor_last_time_step', 'updated_at', 'updated_by',
            'user_name']),
        ('identity', 'users', 'INSERT', ARRAY['id', 'access_failed_count', 'concurrency_stamp', 'created_at', 'created_by',
            'deleted_at', 'deleted_by', 'email', 'email_confirmed', 'full_name', 'is_deleted', 'last_login_at',
            'lockout_enabled', 'lockout_end', 'normalized_email', 'normalized_user_name', 'password_hash', 'phone_number',
            'phone_number_confirmed', 'preferred_language_code', 'role_id', 'security_stamp', 'status', 'status_changed_at',
            'status_reason', 'suspended_until', 'two_factor_enabled', 'two_factor_last_time_step', 'updated_at', 'updated_by',
            'user_name']),
        ('identity', 'users', 'UPDATE', ARRAY['access_failed_count', 'concurrency_stamp', 'created_at', 'created_by',
            'deleted_at', 'deleted_by', 'email', 'email_confirmed', 'full_name', 'is_deleted', 'last_login_at',
            'lockout_enabled', 'lockout_end', 'normalized_email', 'normalized_user_name', 'password_hash', 'phone_number',
            'phone_number_confirmed', 'preferred_language_code', 'role_id', 'security_stamp', 'status', 'status_changed_at',
            'status_reason', 'suspended_until', 'two_factor_enabled', 'two_factor_last_time_step', 'updated_at', 'updated_by',
            'user_name']),
        -- Roles and permissions: read-only catalog; role-permission edits insert and delete mappings (is_delegable is
        -- generated and read back). roles.description is never read.
        ('identity', 'roles', 'SELECT', ARRAY['id', 'name']),
        ('identity', 'permissions', 'SELECT', ARRAY['id', 'code', 'description', 'group', 'is_delegable']),
        ('identity', 'permission_role_eligibility', 'SELECT', ARRAY['permission_id', 'role_id']),
        ('identity', 'role_permissions', 'SELECT', ARRAY['role_id', 'permission_id', 'is_delegable']),
        ('identity', 'role_permissions', 'INSERT', ARRAY['role_id', 'permission_id']),
        -- Sessions and refresh tokens: sign-in, refresh rotation, revocation.
        ('identity', 'sessions', 'SELECT', ARRAY['id', 'created_at', 'expires_at', 'ip_address', 'last_seen_at', 'mfa_verified',
            'revoked_at', 'revoked_reason', 'security_stamp_hash', 'user_agent', 'user_id']),
        ('identity', 'sessions', 'INSERT', ARRAY['id', 'created_at', 'expires_at', 'ip_address', 'last_seen_at', 'mfa_verified',
            'revoked_at', 'revoked_reason', 'security_stamp_hash', 'user_agent', 'user_id']),
        ('identity', 'sessions', 'UPDATE', ARRAY['expires_at', 'last_seen_at', 'revoked_at', 'revoked_reason']),
        ('identity', 'refresh_tokens', 'SELECT', ARRAY['id', 'consumed_at', 'created_at', 'expires_at', 'replaced_by_id',
            'session_id', 'token_hash']),
        ('identity', 'refresh_tokens', 'INSERT', ARRAY['id', 'consumed_at', 'created_at', 'expires_at', 'replaced_by_id',
            'session_id', 'token_hash']),
        ('identity', 'refresh_tokens', 'UPDATE', ARRAY['consumed_at', 'replaced_by_id']),
        -- Account tokens (reset, verification, invitation): issued, superseded and consumed; never read in full.
        ('identity', 'account_tokens', 'SELECT', ARRAY['token_hash', 'purpose', 'user_id', 'consumed_at', 'expires_at']),
        ('identity', 'account_tokens', 'INSERT', ARRAY['id', 'consumed_at', 'created_at', 'expires_at', 'purpose', 'token_hash',
            'user_id']),
        ('identity', 'account_tokens', 'UPDATE', ARRAY['consumed_at']),
        -- Two-factor: challenges, recovery codes (regenerated by delete) and the protected secret (an Identity user token).
        ('identity', 'two_factor_challenges', 'SELECT', ARRAY['id', 'consumed_at', 'expires_at', 'pending_secret', 'purpose',
            'security_stamp_hash', 'token_hash', 'user_id']),
        ('identity', 'two_factor_challenges', 'INSERT', ARRAY['id', 'consumed_at', 'created_at', 'expires_at', 'pending_secret',
            'purpose', 'security_stamp_hash', 'token_hash', 'user_id']),
        ('identity', 'two_factor_challenges', 'UPDATE', ARRAY['consumed_at']),
        ('identity', 'recovery_codes', 'SELECT', ARRAY['user_id', 'code_hash', 'consumed_at']),
        ('identity', 'recovery_codes', 'INSERT', ARRAY['id', 'code_hash', 'consumed_at', 'created_at', 'user_id']),
        ('identity', 'recovery_codes', 'UPDATE', ARRAY['consumed_at']),
        ('identity', 'user_tokens', 'SELECT', ARRAY['user_id', 'login_provider', 'name', 'value']),
        ('identity', 'user_tokens', 'INSERT', ARRAY['user_id', 'login_provider', 'name', 'value']),
        ('identity', 'user_tokens', 'UPDATE', ARRAY['value']),
        -- Class access: staff assignments (inserted and deleted) and Student approvals (status-based; role_id generated).
        -- D5: student profiles are read and get their primary class; no INSERT, no declared_class_id write.
        ('identity', 'user_class_access', 'SELECT', ARRAY['user_id', 'class_id', 'granted_at', 'granted_by', 'role_id']),
        ('identity', 'user_class_access', 'INSERT', ARRAY['user_id', 'class_id', 'granted_at', 'granted_by', 'role_id']),
        ('identity', 'student_class_access', 'SELECT', ARRAY['student_user_id', 'class_id', 'approved_at', 'approved_by',
            'revoked_at', 'revoked_by', 'role_id', 'status']),
        ('identity', 'student_class_access', 'INSERT', ARRAY['student_user_id', 'class_id', 'approved_at', 'approved_by',
            'revoked_at', 'revoked_by', 'status']),
        ('identity', 'student_class_access', 'UPDATE', ARRAY['approved_at', 'approved_by', 'revoked_at', 'revoked_by', 'status']),
        ('identity', 'student_profiles', 'SELECT', ARRAY['user_id', 'created_at', 'created_by', 'created_by_user_id',
            'declared_class_id', 'primary_class_access_status', 'primary_class_id', 'updated_at', 'updated_by']),
        ('identity', 'student_profiles', 'UPDATE', ARRAY['primary_class_id', 'updated_at', 'updated_by']),

        -- Audit (D9): append-only; written with every change and read by the audit-log API.
        ('audit', 'audit_logs', 'SELECT', ARRAY['id', 'action', 'actor_role', 'actor_user_id', 'changes', 'correlation_id',
            'entity_id', 'entity_type', 'ip_address', 'metadata', 'occurred_at', 'outcome', 'user_agent']),
        ('audit', 'audit_logs', 'INSERT', ARRAY['id', 'action', 'actor_role', 'actor_user_id', 'changes', 'correlation_id',
            'entity_id', 'entity_type', 'ip_address', 'metadata', 'occurred_at', 'outcome', 'user_agent']),

        -- Academic reference data: read-only (the class lock is an advisory lock, D2).
        ('academic', 'classes', 'SELECT', ARRAY['id', 'grade']),
        ('academic', 'curriculum_editions', 'SELECT', ARRAY['id', 'board', 'code', 'created_at', 'created_by', 'is_provisional',
            'label', 'official_title', 'official_year', 'primary_language_code', 'status', 'stream', 'updated_at', 'updated_by']),
        -- Academic structure: created, reordered, published, archived, restored and SOFT-deleted (never DELETE). xmin is
        -- the concurrency token. Translations and group assignments are really deleted. A subject's code can be changed
        -- (PUT /academic/subjects/{id}, UpdateSubjectHandler); its class and edition never change.
        ('academic', 'subjects', 'SELECT', ARRAY['id', 'class_id', 'code', 'created_at', 'created_by', 'deleted_at', 'deleted_by',
            'display_order', 'edition_id', 'first_published_at', 'is_deleted', 'published_at', 'status', 'updated_at',
            'updated_by', 'xmin']),
        ('academic', 'subjects', 'INSERT', ARRAY['id', 'class_id', 'code', 'created_at', 'created_by', 'deleted_at', 'deleted_by',
            'display_order', 'edition_id', 'first_published_at', 'is_deleted', 'published_at', 'status', 'updated_at',
            'updated_by']),
        ('academic', 'subjects', 'UPDATE', ARRAY['code', 'deleted_at', 'deleted_by', 'display_order', 'first_published_at',
            'is_deleted', 'published_at', 'status', 'updated_at', 'updated_by']),
        ('academic', 'chapters', 'SELECT', ARRAY['id', 'subject_id', 'created_at', 'created_by', 'deleted_at', 'deleted_by',
            'display_order', 'first_published_at', 'is_deleted', 'published_at', 'status', 'updated_at', 'updated_by', 'xmin']),
        ('academic', 'chapters', 'INSERT', ARRAY['id', 'subject_id', 'created_at', 'created_by', 'deleted_at', 'deleted_by',
            'display_order', 'first_published_at', 'is_deleted', 'published_at', 'status', 'updated_at', 'updated_by']),
        ('academic', 'chapters', 'UPDATE', ARRAY['deleted_at', 'deleted_by', 'display_order', 'first_published_at', 'is_deleted',
            'published_at', 'status', 'updated_at', 'updated_by']),
        ('academic', 'topics', 'SELECT', ARRAY['id', 'chapter_id', 'created_at', 'created_by', 'deleted_at', 'deleted_by',
            'display_order', 'first_published_at', 'is_deleted', 'published_at', 'status', 'updated_at', 'updated_by', 'xmin']),
        ('academic', 'topics', 'INSERT', ARRAY['id', 'chapter_id', 'created_at', 'created_by', 'deleted_at', 'deleted_by',
            'display_order', 'first_published_at', 'is_deleted', 'published_at', 'status', 'updated_at', 'updated_by']),
        ('academic', 'topics', 'UPDATE', ARRAY['deleted_at', 'deleted_by', 'display_order', 'first_published_at', 'is_deleted',
            'published_at', 'status', 'updated_at', 'updated_by']),
        ('academic', 'subtopics', 'SELECT', ARRAY['id', 'topic_id', 'created_at', 'created_by', 'deleted_at', 'deleted_by',
            'display_order', 'first_published_at', 'is_deleted', 'published_at', 'status', 'updated_at', 'updated_by', 'xmin']),
        ('academic', 'subtopics', 'INSERT', ARRAY['id', 'topic_id', 'created_at', 'created_by', 'deleted_at', 'deleted_by',
            'display_order', 'first_published_at', 'is_deleted', 'published_at', 'status', 'updated_at', 'updated_by']),
        ('academic', 'subtopics', 'UPDATE', ARRAY['deleted_at', 'deleted_by', 'display_order', 'first_published_at', 'is_deleted',
            'published_at', 'status', 'updated_at', 'updated_by']),
        ('academic', 'subject_translations', 'SELECT', ARRAY['subject_id', 'language_code', 'created_at', 'created_by',
            'description', 'name', 'updated_at', 'updated_by', 'xmin']),
        ('academic', 'subject_translations', 'INSERT', ARRAY['subject_id', 'language_code', 'created_at', 'created_by',
            'description', 'name', 'updated_at', 'updated_by']),
        ('academic', 'subject_translations', 'UPDATE', ARRAY['description', 'name', 'updated_at', 'updated_by']),
        ('academic', 'chapter_translations', 'SELECT', ARRAY['chapter_id', 'language_code', 'created_at', 'created_by',
            'description', 'name', 'updated_at', 'updated_by', 'xmin']),
        ('academic', 'chapter_translations', 'INSERT', ARRAY['chapter_id', 'language_code', 'created_at', 'created_by',
            'description', 'name', 'updated_at', 'updated_by']),
        ('academic', 'chapter_translations', 'UPDATE', ARRAY['description', 'name', 'updated_at', 'updated_by']),
        ('academic', 'topic_translations', 'SELECT', ARRAY['topic_id', 'language_code', 'created_at', 'created_by',
            'description', 'name', 'updated_at', 'updated_by', 'xmin']),
        ('academic', 'topic_translations', 'INSERT', ARRAY['topic_id', 'language_code', 'created_at', 'created_by',
            'description', 'name', 'updated_at', 'updated_by']),
        ('academic', 'topic_translations', 'UPDATE', ARRAY['description', 'name', 'updated_at', 'updated_by']),
        ('academic', 'subtopic_translations', 'SELECT', ARRAY['subtopic_id', 'language_code', 'created_at', 'created_by',
            'description', 'name', 'updated_at', 'updated_by', 'xmin']),
        ('academic', 'subtopic_translations', 'INSERT', ARRAY['subtopic_id', 'language_code', 'created_at', 'created_by',
            'description', 'name', 'updated_at', 'updated_by']),
        ('academic', 'subtopic_translations', 'UPDATE', ARRAY['description', 'name', 'updated_at', 'updated_by']),
        ('academic', 'subject_groups', 'SELECT', ARRAY['subject_id', 'group_code']),
        ('academic', 'subject_groups', 'INSERT', ARRAY['subject_id', 'group_code']),

        -- Content governance: written with explicit SQL (the triggers enforce the state machine); nothing is deleted
        -- except Draft translations. The deferred consistency trigger reads whole item rows (SELECT *).
        -- L2.1: sort_order (the insert trigger reads the anchor's last position; inserts never name it).
        ('content', 'items', 'SELECT', ARRAY['id', 'anchor_kind', 'archived_at', 'archived_by', 'chapter_id', 'class_id',
            'content_type', 'created_at', 'created_by', 'is_preview', 'published_state', 'published_version_id', 'status',
            'subject_id', 'subtopic_id', 'topic_id', 'sort_order', 'xmin']),
        ('content', 'items', 'INSERT', ARRAY['id', 'class_id', 'anchor_kind', 'subject_id', 'chapter_id', 'topic_id',
            'subtopic_id', 'content_type', 'status', 'created_by', 'created_at']),
        -- C.2: is_preview, the free-preview designation (set and cleared by the API). L2.1: sort_order (reorders).
        ('content', 'items', 'UPDATE', ARRAY['status', 'archived_by', 'archived_at', 'published_version_id', 'is_preview',
            'sort_order']),
        ('content', 'versions', 'SELECT', ARRAY['id', 'approval_decision_id', 'approval_kind', 'archived_at', 'archived_by',
            'author_id', 'created_at', 'item_id', 'number', 'published_at', 'required_language_code', 'restore_decision_id',
            'restore_kind', 'retracted_at', 'revision_decision_id', 'revision_kind', 'source_version_id', 'state',
            'submitted_at', 'superseded_at', 'withdrawal_reason', 'withdrawal_reason_category', 'withdrawn_at', 'withdrawn_by',
            'kind', 'xmin']),
        -- L2.1: kind, a lesson version's kind (set on insert, changed only while a Draft; the triggers enforce it).
        ('content', 'versions', 'INSERT', ARRAY['id', 'item_id', 'number', 'state', 'author_id', 'source_version_id',
            'created_at', 'kind']),
        ('content', 'versions', 'UPDATE', ARRAY['state', 'submitted_at', 'required_language_code', 'retracted_at',
            'revision_decision_id', 'superseded_at', 'published_at', 'approval_decision_id', 'restore_decision_id',
            'withdrawn_by', 'withdrawn_at', 'withdrawal_reason_category', 'withdrawal_reason', 'archived_by', 'archived_at',
            'kind']),
        ('content', 'version_decisions', 'SELECT', ARRAY['id', 'actor_id', 'author_id', 'created_at', 'kind', 'text',
            'version_id']),
        ('content', 'version_decisions', 'INSERT', ARRAY['id', 'actor_id', 'author_id', 'created_at', 'kind', 'text',
            'version_id']),
        ('content', 'text_note_translations', 'SELECT', ARRAY['version_id', 'language_code', 'body', 'created_at', 'title',
            'updated_at']),
        ('content', 'text_note_translations', 'INSERT', ARRAY['version_id', 'language_code', 'title', 'body', 'created_at']),
        ('content', 'text_note_translations', 'UPDATE', ARRAY['title', 'body', 'updated_at']),
        -- A Draft's files (OB-61): inserted, read and deleted, never updated (a trigger also refuses UPDATE).
        ('content', 'version_assets', 'SELECT', ARRAY['id', 'version_id', 'kind', 'file_name', 'size_bytes', 'sha256',
            'storage_key', 'created_by', 'created_at']),
        ('content', 'version_assets', 'INSERT', ARRAY['id', 'version_id', 'kind', 'file_name', 'size_bytes', 'sha256',
            'storage_key', 'created_by', 'created_at']),
        -- L4 question bank: a Draft question is replaced whole (its rows deleted and inserted again; the triggers allow
        -- Drafts of McqQuestion items only); question_details is upserted (ON CONFLICT DO UPDATE). Read with the versions
        -- (EF Core loads the whole rows) and by the quiz pool and attempt grading.
        ('content', 'question_details', 'SELECT', ARRAY['version_id', 'difficulty', 'tags', 'created_at', 'updated_at']),
        ('content', 'question_details', 'INSERT', ARRAY['version_id', 'difficulty', 'tags', 'created_at']),
        ('content', 'question_details', 'UPDATE', ARRAY['difficulty', 'tags', 'updated_at']),
        ('content', 'question_options', 'SELECT', ARRAY['id', 'version_id', 'position', 'is_correct']),
        ('content', 'question_options', 'INSERT', ARRAY['id', 'version_id', 'position', 'is_correct']),
        ('content', 'question_option_translations', 'SELECT', ARRAY['option_id', 'version_id', 'language_code', 'text']),
        ('content', 'question_option_translations', 'INSERT', ARRAY['option_id', 'version_id', 'language_code', 'text']),
        ('content', 'question_explanations', 'SELECT', ARRAY['version_id', 'language_code', 'text']),
        ('content', 'question_explanations', 'INSERT', ARRAY['version_id', 'language_code', 'text']),
        -- L6.2 CQ authoring: a Draft CQ is replaced whole (its rows deleted and inserted again; the triggers allow Drafts
        -- of CqQuestion items only); its difficulty and tags are question_details rows (above). Read with the versions
        -- (admin only: the model answers and marking guides are never read for Students).
        ('content', 'cq_parts', 'SELECT', ARRAY['id', 'version_id', 'position', 'marks']),
        ('content', 'cq_parts', 'INSERT', ARRAY['id', 'version_id', 'position', 'marks']),
        ('content', 'cq_part_prompts', 'SELECT', ARRAY['part_id', 'version_id', 'language_code', 'text']),
        ('content', 'cq_part_prompts', 'INSERT', ARRAY['part_id', 'version_id', 'language_code', 'text']),
        ('content', 'cq_part_answers', 'SELECT', ARRAY['part_id', 'version_id', 'language_code', 'model_answer', 'marking_guide']),
        ('content', 'cq_part_answers', 'INSERT', ARRAY['part_id', 'version_id', 'language_code', 'model_answer', 'marking_guide']),
        -- L3.1 video lessons: reservations are inserted (their status changes only through content.record_video_status)
        -- and read with the versions; a Draft's link is deleted and inserted again (the triggers allow Drafts of Video
        -- items only). The class and creator of a reservation are written, never read.
        ('content', 'videos', 'SELECT', ARRAY['id', 'item_id', 'version_id', 'provider_video_id', 'status', 'failure_code',
                                              'max_bytes', 'max_duration_seconds', 'size_bytes', 'duration_seconds',
                                              'upload_expires_at', 'created_at', 'status_changed_at', 'ready_at']),
        ('content', 'videos', 'INSERT', ARRAY['id', 'item_id', 'version_id', 'class_id', 'status', 'max_bytes',
                                              'max_duration_seconds', 'created_by', 'created_at', 'status_changed_at']),
        ('content', 'version_videos', 'SELECT', ARRAY['version_id', 'video_id']),
        ('content', 'version_videos', 'INSERT', ARRAY['version_id', 'video_id', 'linked_at']),

        -- L5 practice quizzes: created, edited while Draft (texts and rules replaced: deleted and inserted again),
        -- published, unpublished, archived, designated as previews; never deleted. xmin is the concurrency token; the
        -- quiz row is locked FOR UPDATE by admin writes and FOR SHARE by attempt starts and the Draft-only triggers.
        ('assessment', 'quizzes', 'SELECT', ARRAY['id', 'class_id', 'anchor_kind', 'subject_id', 'chapter_id', 'topic_id',
            'subtopic_id', 'status', 'is_preview', 'created_by', 'created_at', 'updated_at', 'published_at', 'published_by',
            'archived_at', 'xmin']),
        ('assessment', 'quizzes', 'INSERT', ARRAY['id', 'class_id', 'anchor_kind', 'subject_id', 'chapter_id', 'topic_id',
            'subtopic_id', 'status', 'created_by', 'created_at']),
        ('assessment', 'quizzes', 'UPDATE', ARRAY['status', 'is_preview', 'updated_at', 'published_at', 'published_by',
            'archived_at']),
        ('assessment', 'quiz_translations', 'SELECT', ARRAY['quiz_id', 'language_code', 'title', 'description']),
        ('assessment', 'quiz_translations', 'INSERT', ARRAY['quiz_id', 'language_code', 'title', 'description']),
        ('assessment', 'quiz_rules', 'SELECT', ARRAY['quiz_id', 'position', 'difficulty', 'question_count']),
        ('assessment', 'quiz_rules', 'INSERT', ARRAY['quiz_id', 'position', 'difficulty', 'question_count']),
        -- Student attempts: started (INSERT ... ON CONFLICT (quiz_id, student_id) WHERE status = 'InProgress' DO
        -- NOTHING), locked FOR UPDATE and submitted once; each question answered once; never deleted.
        ('assessment', 'quiz_attempts', 'SELECT', ARRAY['id', 'quiz_id', 'student_id', 'class_id', 'status', 'question_count',
            'correct_count', 'started_at', 'submitted_at']),
        ('assessment', 'quiz_attempts', 'INSERT', ARRAY['id', 'quiz_id', 'student_id', 'class_id', 'status', 'question_count',
            'started_at']),
        ('assessment', 'quiz_attempts', 'UPDATE', ARRAY['status', 'correct_count', 'submitted_at']),
        ('assessment', 'attempt_questions', 'SELECT', ARRAY['attempt_id', 'position', 'item_id', 'version_id', 'option_order',
            'selected_option_ids', 'is_correct']),
        ('assessment', 'attempt_questions', 'INSERT', ARRAY['attempt_id', 'position', 'item_id', 'version_id', 'option_order']),
        ('assessment', 'attempt_questions', 'UPDATE', ARRAY['selected_option_ids', 'is_correct']),
        -- L6.1 timed tests: created and edited while Draft (texts and questions replaced: deleted and inserted again),
        -- pinned and published, unpublished without attempts, archived, designated as previews; never deleted. xmin is
        -- the concurrency token. Question reservations are upserted (INSERT ... ON CONFLICT (item_id) DO UPDATE).
        ('assessment', 'tests', 'SELECT', ARRAY['id', 'class_id', 'anchor_kind', 'subject_id', 'chapter_id', 'topic_id',
            'subtopic_id', 'status', 'is_preview', 'duration_minutes', 'opens_at', 'closes_at', 'max_attempts', 'created_by',
            'created_at', 'updated_at', 'published_at', 'published_by', 'archived_at', 'xmin']),
        ('assessment', 'tests', 'INSERT', ARRAY['id', 'class_id', 'anchor_kind', 'subject_id', 'chapter_id', 'topic_id',
            'subtopic_id', 'status', 'duration_minutes', 'opens_at', 'closes_at', 'max_attempts', 'created_by', 'created_at']),
        ('assessment', 'tests', 'UPDATE', ARRAY['status', 'is_preview', 'duration_minutes', 'opens_at', 'closes_at',
            'max_attempts', 'updated_at', 'published_at', 'published_by', 'archived_at']),
        ('assessment', 'test_translations', 'SELECT', ARRAY['test_id', 'language_code', 'title', 'description']),
        ('assessment', 'test_translations', 'INSERT', ARRAY['test_id', 'language_code', 'title', 'description']),
        ('assessment', 'test_questions', 'SELECT', ARRAY['test_id', 'position', 'item_id', 'version_id']),
        ('assessment', 'test_questions', 'INSERT', ARRAY['test_id', 'position', 'item_id']),
        ('assessment', 'test_questions', 'UPDATE', ARRAY['version_id']),
        ('assessment', 'reserved_questions', 'SELECT', ARRAY['item_id', 'is_reserved', 'changed_by', 'changed_at']),
        ('assessment', 'reserved_questions', 'INSERT', ARRAY['item_id', 'is_reserved', 'changed_by', 'changed_at']),
        ('assessment', 'reserved_questions', 'UPDATE', ARRAY['is_reserved', 'changed_by', 'changed_at']),
        -- Test attempts: numbered per Student and test (INSERT ... ON CONFLICT DO NOTHING), locked FOR UPDATE, answers
        -- saved until the server deadline, finished once (Submitted or Expired) and graded; never deleted.
        ('assessment', 'test_attempts', 'SELECT', ARRAY['id', 'test_id', 'student_id', 'class_id', 'attempt_number', 'status',
            'question_count', 'correct_count', 'started_at', 'deadline_at', 'finished_at']),
        ('assessment', 'test_attempts', 'INSERT', ARRAY['id', 'test_id', 'student_id', 'class_id', 'attempt_number', 'status',
            'question_count', 'started_at', 'deadline_at']),
        ('assessment', 'test_attempts', 'UPDATE', ARRAY['status', 'correct_count', 'finished_at']),
        ('assessment', 'test_attempt_answers', 'SELECT', ARRAY['attempt_id', 'position', 'test_id', 'question_position',
            'version_id', 'option_order', 'selected_option_ids', 'is_correct']),
        ('assessment', 'test_attempt_answers', 'INSERT', ARRAY['attempt_id', 'position', 'test_id', 'question_position',
            'version_id', 'option_order']),
        ('assessment', 'test_attempt_answers', 'UPDATE', ARRAY['selected_option_ids', 'is_correct']),
        -- L6.3 CQ answers and manual grading: one row per CQ sub-question of an attempt (inserted at start, answer text
        -- autosaved while InProgress, graded once finished, until the results are released); one grader assignment per
        -- attempt (upserted: INSERT ... ON CONFLICT (attempt_id) DO UPDATE; xmin mapped); one release per test with CQs.
        -- Never deleted (triggers refuse). Students read model answers only through assessment.released_cq_model_answers
        -- (PUBLIC EXECUTE, SECURITY INVOKER: it relies on lp_api's SELECT on content.cq_part_answers above).
        ('assessment', 'test_attempt_cq_parts', 'SELECT', ARRAY['attempt_id', 'position', 'part_id', 'version_id',
            'part_position', 'max_marks', 'answer_text', 'answered_at', 'marks', 'comment', 'graded_by', 'graded_at']),
        ('assessment', 'test_attempt_cq_parts', 'INSERT', ARRAY['attempt_id', 'position', 'part_id', 'version_id',
            'part_position', 'max_marks']),
        ('assessment', 'test_attempt_cq_parts', 'UPDATE', ARRAY['answer_text', 'answered_at', 'marks', 'comment', 'graded_by',
            'graded_at']),
        ('assessment', 'test_attempt_graders', 'SELECT', ARRAY['attempt_id', 'grader_id', 'changed_at', 'xmin']),
        ('assessment', 'test_attempt_graders', 'INSERT', ARRAY['attempt_id', 'grader_id', 'changed_at']),
        ('assessment', 'test_attempt_graders', 'UPDATE', ARRAY['grader_id', 'changed_at']),
        ('assessment', 'test_result_releases', 'SELECT', ARRAY['test_id', 'released_by', 'released_at']),
        ('assessment', 'test_result_releases', 'INSERT', ARRAY['test_id', 'released_by', 'released_at']),
        -- L8a revision practice: started (INSERT ... ON CONFLICT (student_id, class_id) WHERE status = 'InProgress' DO
        -- NOTHING), locked FOR UPDATE and submitted once; each question answered once; never deleted (triggers refuse).
        ('assessment', 'revision_attempts', 'SELECT', ARRAY['id', 'student_id', 'class_id', 'status', 'question_count',
            'correct_count', 'started_at', 'submitted_at']),
        ('assessment', 'revision_attempts', 'INSERT', ARRAY['id', 'student_id', 'class_id', 'status', 'question_count',
            'started_at']),
        ('assessment', 'revision_attempts', 'UPDATE', ARRAY['status', 'correct_count', 'submitted_at']),
        ('assessment', 'revision_attempt_questions', 'SELECT', ARRAY['attempt_id', 'position', 'item_id', 'version_id',
            'option_order', 'selected_option_ids', 'is_correct']),
        ('assessment', 'revision_attempt_questions', 'INSERT', ARRAY['attempt_id', 'position', 'item_id', 'version_id',
            'option_order']),
        ('assessment', 'revision_attempt_questions', 'UPDATE', ARRAY['selected_option_ids', 'is_correct']),

        -- L9a Student tools: bookmarks are added and removed (never changed); notes are added, their text replaced one
        -- version step at a time (UPDATE of the text, version and time only) and removed. The text is a parameter only.
        ('student_tools', 'bookmarks', 'SELECT', ARRAY['id', 'student_id', 'target_kind', 'content_item_id', 'quiz_id', 'test_id',
            'class_id', 'created_at']),
        ('student_tools', 'bookmarks', 'INSERT', ARRAY['id', 'student_id', 'target_kind', 'content_item_id', 'quiz_id', 'test_id',
            'class_id', 'created_at']),
        ('student_tools', 'notes', 'SELECT', ARRAY['id', 'student_id', 'content_item_id', 'class_id', 'body', 'version', 'created_at',
            'updated_at']),
        ('student_tools', 'notes', 'INSERT', ARRAY['id', 'student_id', 'content_item_id', 'class_id', 'body', 'version', 'created_at',
            'updated_at']),
        ('student_tools', 'notes', 'UPDATE', ARRAY['body', 'version', 'updated_at']),

        -- The outbox: the API enqueues account-token emails and cancels superseded ones. It never reads a payload or the
        -- delivery columns (the Worker delivers); SELECT covers only what the cancel statement reads.
        ('notification', 'outbox_messages', 'SELECT', ARRAY['recipient_user_id', 'kind', 'status', 'created_at']),
        ('notification', 'outbox_messages', 'INSERT', ARRAY['id', 'kind', 'recipient_user_id', 'protected_payload', 'status',
            'created_at', 'expires_at', 'status_changed_at', 'next_attempt_at', 'attempts', 'lease_until', 'claim_id']),
        ('notification', 'outbox_messages', 'UPDATE', ARRAY['status', 'protected_payload', 'lease_until', 'claim_id',
            'status_changed_at'])
$expected$;

CREATE FUNCTION pg_temp.lp_api_expected() RETURNS TABLE (schema_name text, table_name text, column_name text, privilege text)
LANGUAGE sql IMMUTABLE AS $expanded$
    SELECT g.schema_name, g.table_name, c.column_name, g.privilege
      FROM pg_temp.lp_api_expected_groups() g CROSS JOIN LATERAL unnest(g.columns) AS c(column_name)
$expanded$;

-- The only table-level privileges: DELETE on the twenty-four tables whose rows the API really deletes.
CREATE FUNCTION pg_temp.lp_api_expected_tables() RETURNS TABLE (schema_name text, table_name text, privilege text)
LANGUAGE sql IMMUTABLE AS $tables$
    VALUES
        ('academic', 'subject_translations', 'DELETE'),   -- a removed translation
        ('academic', 'chapter_translations', 'DELETE'),
        ('academic', 'topic_translations', 'DELETE'),
        ('academic', 'subtopic_translations', 'DELETE'),
        ('academic', 'subject_groups', 'DELETE'),         -- a subject's group assignments replaced
        ('content', 'text_note_translations', 'DELETE'),  -- a Draft's removed languages (the trigger allows Drafts only)
        ('content', 'version_assets', 'DELETE'),          -- a Draft's removed file (the trigger allows Drafts only)
        ('content', 'question_options', 'DELETE'),        -- L4: a Draft question replaced whole (Drafts only)
        ('content', 'question_option_translations', 'DELETE'),
        ('content', 'question_explanations', 'DELETE'),
        ('content', 'cq_parts', 'DELETE'),                -- L6.2: a Draft CQ replaced whole (Drafts only)
        ('content', 'cq_part_prompts', 'DELETE'),
        ('content', 'cq_part_answers', 'DELETE'),
        ('content', 'version_videos', 'DELETE'),          -- L3.1: a Draft's video link replaced or removed (Drafts only)
        ('assessment', 'quiz_translations', 'DELETE'),    -- L5: a Draft quiz's texts and rules replaced (Drafts only)
        ('assessment', 'quiz_rules', 'DELETE'),
        ('assessment', 'test_translations', 'DELETE'),    -- L6.1: a Draft test's texts and questions replaced (Drafts only)
        ('assessment', 'test_questions', 'DELETE'),
        ('identity', 'user_class_access', 'DELETE'),      -- a staff class assignment removed
        ('identity', 'role_permissions', 'DELETE'),       -- a permission removed from a role
        ('identity', 'recovery_codes', 'DELETE'),         -- recovery codes regenerated or two-factor disabled
        ('identity', 'user_tokens', 'DELETE'),            -- the two-factor secret removed
        ('student_tools', 'bookmarks', 'DELETE'),         -- L9a: a Student removes their bookmark
        ('student_tools', 'notes', 'DELETE')              -- L9a: a Student deletes their note for good
$tables$;

-- OB-61, L3.1 and L3.2a B2: the only SECURITY DEFINER functions allowed (the same list in the Worker script), and the
-- ones lp_api executes (not the two L3.2a B2 functions: they are the Worker's).
CREATE FUNCTION pg_temp.lp_api_definer_functions() RETURNS TABLE (signature text) LANGUAGE sql IMMUTABLE AS $definers$
    VALUES ('content.reserve_asset_object(text, interval)'),
           ('content.version_assets_attach_object()'),
           ('content.version_assets_release_object()'),
           ('content.quarantine_asset_object(text)'),
           ('content.retire_unwritten_asset_object(text)'),
           ('content.complete_asset_object_release(text)'),
           ('content.quarantine_inconsistent_asset_objects()'),
           ('content.claim_asset_objects(integer)'),
           ('content.complete_asset_object_delete(text, uuid)'),
           ('content.complete_asset_object_purge(text, uuid)'),
           ('content.record_asset_object_failure(text, uuid, text)'),
           ('content.record_video_status(uuid, text, text, timestamp with time zone, bigint, integer, text, timestamp with time zone)'),
           ('content.claim_video_status_checks(integer)'),
           ('content.record_video_status_check(uuid, uuid, text, bigint, integer, text, timestamp with time zone, text, text)')
$definers$;

CREATE FUNCTION pg_temp.lp_api_executes() RETURNS TABLE (signature text) LANGUAGE sql IMMUTABLE AS $executes$
    VALUES ('content.reserve_asset_object(text, interval)'),
           ('content.quarantine_asset_object(text)'),
           ('content.retire_unwritten_asset_object(text)'),
           ('content.complete_asset_object_release(text)'),
           ('content.record_video_status(uuid, text, text, timestamp with time zone, bigint, integer, text, timestamp with time zone)')
$executes$;

-- Every deviation from the proposed model, one line each (empty when the state is correct). With complete = false the
-- expected privileges may still be missing (before granting); with complete = true they must all be present.
CREATE FUNCTION pg_temp.lp_api_violations(complete boolean) RETURNS SETOF text LANGUAGE sql STABLE AS $violations$
    WITH api AS (SELECT oid FROM pg_catalog.pg_roles WHERE rolname = 'lp_api'),
    owner AS (SELECT oid FROM pg_catalog.pg_roles WHERE rolname = 'lp_schema_owner'),
    -- lp_api: every non-system schema (hangfire and public included). PUBLIC: as in the Worker script (hangfire has
    -- its own reviewed privileges).
    any_schema AS (
        SELECT n.oid, n.nspname, n.nspowner, n.nspacl FROM pg_catalog.pg_namespace n
         WHERE n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast')
           AND n.nspname NOT LIKE 'pg\_temp\_%' AND n.nspname NOT LIKE 'pg\_toast\_temp\_%'),
    app_schema AS (SELECT * FROM any_schema WHERE nspname <> 'hangfire'),
    expected AS (SELECT * FROM pg_temp.lp_api_expected()),
    expected_table AS (SELECT * FROM pg_temp.lp_api_expected_tables()),
    granted_schema(name) AS (VALUES ('platform'), ('identity'), ('audit'), ('academic'), ('content'), ('notification'), ('assessment'), ('student_tools')),
    definer AS (SELECT d.signature, pg_catalog.to_regprocedure(d.signature) AS oid FROM pg_temp.lp_api_definer_functions() d),
    executes AS (SELECT e.signature, pg_catalog.to_regprocedure(e.signature) AS oid FROM pg_temp.lp_api_executes() e),
    granted_table AS (SELECT DISTINCT schema_name, table_name FROM expected
                      UNION SELECT schema_name, table_name FROM expected_table),
    -- System columns too (xmin is granted; any other system-column grant is a deviation).
    column_acl AS (
        SELECT s.nspname, c.relname, a.attname, x.grantee, x.privilege_type, x.is_grantable
          FROM any_schema s JOIN pg_catalog.pg_class c ON c.relnamespace = s.oid
          JOIN pg_catalog.pg_attribute a ON a.attrelid = c.oid AND NOT a.attisdropped
          CROSS JOIN LATERAL pg_catalog.aclexplode(a.attacl) x)
    -- Roles.
    SELECT 'role lp_api does not exist' WHERE NOT EXISTS (SELECT 1 FROM api)
    UNION ALL
    SELECT 'role lp_schema_owner does not exist' WHERE NOT EXISTS (SELECT 1 FROM owner)
    UNION ALL
    SELECT 'role lp_api has a privileged attribute (superuser, createdb, createrole, replication or bypassrls)'
      FROM pg_catalog.pg_roles r WHERE r.rolname = 'lp_api'
       AND (r.rolsuper OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolbypassrls)
    UNION ALL
    SELECT 'role lp_schema_owner can log in' FROM pg_catalog.pg_roles WHERE rolname = 'lp_schema_owner' AND rolcanlogin
    UNION ALL
    SELECT format('membership: %s is a member of %s', pg_catalog.pg_get_userbyid(a.member), pg_catalog.pg_get_userbyid(a.roleid))
      FROM pg_catalog.pg_auth_members a, api WHERE a.member = api.oid OR a.roleid = api.oid
    UNION ALL
    -- lp_api owns nothing.
    SELECT format('lp_api owns schema %s', n.nspname) FROM pg_catalog.pg_namespace n, api WHERE n.nspowner = api.oid
    UNION ALL
    SELECT format('lp_api owns relation %s', c.oid::regclass) FROM pg_catalog.pg_class c, api WHERE c.relowner = api.oid
    UNION ALL
    SELECT format('lp_api owns function %s', p.oid::regprocedure) FROM pg_catalog.pg_proc p, api WHERE p.proowner = api.oid
    UNION ALL
    SELECT format('lp_api owns type %s', t.oid::regtype) FROM pg_catalog.pg_type t, api WHERE t.typowner = api.oid
    UNION ALL
    SELECT format('lp_api owns database %s', d.datname) FROM pg_catalog.pg_database d, api WHERE d.datdba = api.oid
    UNION ALL
    SELECT format('lp_api owns large object %s', l.oid) FROM pg_catalog.pg_largeobject_metadata l, api WHERE l.lomowner = api.oid
    UNION ALL
    -- The granted schemas and tables exist and belong to lp_schema_owner; every granted column exists.
    SELECT format('schema %s is missing', g.name) FROM granted_schema g
     WHERE NOT EXISTS (SELECT 1 FROM pg_catalog.pg_namespace n WHERE n.nspname = g.name)
    UNION ALL
    SELECT format('schema %s is owned by %s, not lp_schema_owner', n.nspname, pg_catalog.pg_get_userbyid(n.nspowner))
      FROM pg_catalog.pg_namespace n JOIN granted_schema g ON g.name = n.nspname
     WHERE pg_catalog.pg_get_userbyid(n.nspowner) <> 'lp_schema_owner'
    UNION ALL
    SELECT format('table %s.%s is missing', t.schema_name, t.table_name) FROM granted_table t
     WHERE NOT EXISTS (SELECT 1 FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
                        WHERE n.nspname = t.schema_name AND c.relname = t.table_name AND c.relkind = 'r')
    UNION ALL
    SELECT format('table %s.%s is owned by %s, not lp_schema_owner', n.nspname, c.relname, pg_catalog.pg_get_userbyid(c.relowner))
      FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
      JOIN granted_table t ON t.schema_name = n.nspname AND t.table_name = c.relname
     WHERE pg_catalog.pg_get_userbyid(c.relowner) <> 'lp_schema_owner'
    UNION ALL
    SELECT format('column %s.%s.%s is missing', e.schema_name, e.table_name, e.column_name) FROM expected e
     WHERE NOT EXISTS (SELECT 1 FROM pg_catalog.pg_attribute a JOIN pg_catalog.pg_class c ON c.oid = a.attrelid
                         JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
                        WHERE n.nspname = e.schema_name AND c.relname = e.table_name AND a.attname = e.column_name
                          AND NOT a.attisdropped)
    UNION ALL
    -- Database: lp_api may hold CONNECT only; PUBLIC never CREATE.
    SELECT format('database %s: %s has %s%s', d.datname, CASE x.grantee WHEN 0 THEN 'PUBLIC' ELSE pg_catalog.pg_get_userbyid(x.grantee) END,
                  x.privilege_type, CASE WHEN x.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END)
      FROM pg_catalog.pg_database d CROSS JOIN LATERAL pg_catalog.aclexplode(d.datacl) x
     WHERE d.datname = current_database()
       AND ((x.grantee = (SELECT oid FROM api) AND (x.privilege_type <> 'CONNECT' OR x.is_grantable))
         OR (x.grantee = 0 AND x.privilege_type = 'CREATE'))
    UNION ALL
    -- Schemas: lp_api USAGE on the eight application schemas only (never hangfire, never public);
    -- PUBLIC nothing except USAGE on schema public.
    SELECT format('schema %s: lp_api has %s%s', s.nspname, x.privilege_type, CASE WHEN x.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END)
      FROM any_schema s CROSS JOIN LATERAL pg_catalog.aclexplode(s.nspacl) x
     WHERE x.grantee = (SELECT oid FROM api)
       AND NOT (x.privilege_type = 'USAGE' AND NOT x.is_grantable AND s.nspname IN (SELECT name FROM granted_schema))
    UNION ALL
    SELECT format('schema %s: PUBLIC has %s%s', s.nspname, x.privilege_type, CASE WHEN x.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END)
      FROM app_schema s CROSS JOIN LATERAL pg_catalog.aclexplode(s.nspacl) x
     WHERE x.grantee = 0 AND NOT (s.nspname = 'public' AND x.privilege_type = 'USAGE' AND NOT x.is_grantable)
    UNION ALL
    -- Relations (tables, views, sequences, ...): lp_api only the expected table-level DELETEs, never grantable, in any
    -- schema; PUBLIC nothing outside hangfire.
    SELECT format('%s: lp_api has %s%s (table level)', c.oid::regclass, x.privilege_type,
                  CASE WHEN x.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END)
      FROM any_schema s JOIN pg_catalog.pg_class c ON c.relnamespace = s.oid CROSS JOIN LATERAL pg_catalog.aclexplode(c.relacl) x
     WHERE x.grantee = (SELECT oid FROM api)
       AND (x.is_grantable OR c.relkind <> 'r' OR NOT EXISTS (
                SELECT 1 FROM expected_table t
                 WHERE t.schema_name = s.nspname AND t.table_name = c.relname AND t.privilege = x.privilege_type))
    UNION ALL
    SELECT format('%s: PUBLIC has %s%s (table level)', c.oid::regclass, x.privilege_type,
                  CASE WHEN x.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END)
      FROM app_schema s JOIN pg_catalog.pg_class c ON c.relnamespace = s.oid CROSS JOIN LATERAL pg_catalog.aclexplode(c.relacl) x
     WHERE x.grantee = 0
    UNION ALL
    -- Columns: lp_api exactly the expected set (any schema), never grantable; PUBLIC nothing outside hangfire.
    SELECT format('%s.%s.%s: %s has %s%s', ca.nspname, ca.relname, ca.attname,
                  CASE ca.grantee WHEN 0 THEN 'PUBLIC' ELSE pg_catalog.pg_get_userbyid(ca.grantee) END,
                  ca.privilege_type, CASE WHEN ca.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END)
      FROM column_acl ca
     WHERE (ca.grantee = 0 AND ca.nspname <> 'hangfire')
        OR (ca.grantee = (SELECT oid FROM api)
            AND (ca.is_grantable OR NOT EXISTS (SELECT 1 FROM expected e
                                                 WHERE e.schema_name = ca.nspname AND e.table_name = ca.relname
                                                   AND e.column_name = ca.attname AND e.privilege = ca.privilege_type)))
    UNION ALL
    -- Functions: lp_api only EXECUTE, never grantable, on its five approved functions. Types, large objects, languages
    -- and foreign objects: no explicit privilege for lp_api.
    SELECT format('function %s: lp_api has %s%s', p.oid::regprocedure, x.privilege_type, CASE WHEN x.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END)
      FROM pg_catalog.pg_proc p CROSS JOIN LATERAL pg_catalog.aclexplode(p.proacl) x
     WHERE x.grantee = (SELECT oid FROM api)
       AND NOT (x.privilege_type = 'EXECUTE' AND NOT x.is_grantable AND p.oid IN (SELECT oid FROM executes WHERE oid IS NOT NULL))
    UNION ALL
    SELECT format('type %s: lp_api has %s', t.oid::regtype, x.privilege_type)
      FROM pg_catalog.pg_type t CROSS JOIN LATERAL pg_catalog.aclexplode(t.typacl) x WHERE x.grantee = (SELECT oid FROM api)
    UNION ALL
    SELECT format('large object %s: lp_api has %s', l.oid, x.privilege_type)
      FROM pg_catalog.pg_largeobject_metadata l CROSS JOIN LATERAL pg_catalog.aclexplode(l.lomacl) x WHERE x.grantee = (SELECT oid FROM api)
    UNION ALL
    SELECT format('language %s: lp_api has %s', g.lanname, x.privilege_type)
      FROM pg_catalog.pg_language g CROSS JOIN LATERAL pg_catalog.aclexplode(g.lanacl) x WHERE x.grantee = (SELECT oid FROM api)
    UNION ALL
    SELECT format('foreign data wrapper %s: lp_api has %s', f.fdwname, x.privilege_type)
      FROM pg_catalog.pg_foreign_data_wrapper f CROSS JOIN LATERAL pg_catalog.aclexplode(f.fdwacl) x WHERE x.grantee = (SELECT oid FROM api)
    UNION ALL
    SELECT format('foreign server %s: lp_api has %s', f.srvname, x.privilege_type)
      FROM pg_catalog.pg_foreign_server f CROSS JOIN LATERAL pg_catalog.aclexplode(f.srvacl) x WHERE x.grantee = (SELECT oid FROM api)
    UNION ALL
    -- Default privileges: none of lp_api's own, none for lp_api anywhere.
    SELECT format('default privileges of %s in %s for %s: %s has %s',
                  pg_catalog.pg_get_userbyid(d.defaclrole), coalesce(n.nspname, 'every schema'), d.defaclobjtype,
                  CASE x.grantee WHEN 0 THEN 'PUBLIC' ELSE pg_catalog.pg_get_userbyid(x.grantee) END, x.privilege_type)
      FROM pg_catalog.pg_default_acl d
      LEFT JOIN pg_catalog.pg_namespace n ON n.oid = d.defaclnamespace
      CROSS JOIN LATERAL pg_catalog.aclexplode(d.defaclacl) x
     WHERE d.defaclrole = (SELECT oid FROM api) OR x.grantee = (SELECT oid FROM api)
    UNION ALL
    -- SECURITY DEFINER: only the fourteen approved functions (PUBLIC may EXECUTE functions by default) ...
    SELECT format('function %s is SECURITY DEFINER and not approved', p.oid::regprocedure)
      FROM pg_catalog.pg_proc p JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace
     WHERE p.prosecdef AND n.nspname NOT IN ('pg_catalog', 'information_schema')
       AND p.oid NOT IN (SELECT oid FROM definer WHERE oid IS NOT NULL)
    UNION ALL
    -- ... each present, SECURITY DEFINER, owned by lp_schema_owner, with exactly the hardened search_path ...
    SELECT format('approved function %s is missing', d.signature) FROM definer d WHERE d.oid IS NULL
    UNION ALL
    SELECT format('approved function %s is not SECURITY DEFINER, not owned by lp_schema_owner or not hardened', p.oid::regprocedure)
      FROM definer d JOIN pg_catalog.pg_proc p ON p.oid = d.oid
     WHERE NOT p.prosecdef OR pg_catalog.pg_get_userbyid(p.proowner) <> 'lp_schema_owner'
        OR p.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog, pg_temp']::text[]
    UNION ALL
    -- ... and never executable by PUBLIC (a NULL ACL means the default, which includes PUBLIC EXECUTE).
    SELECT format('approved function %s: PUBLIC has EXECUTE', p.oid::regprocedure)
      FROM definer d JOIN pg_catalog.pg_proc p ON p.oid = d.oid
      CROSS JOIN LATERAL pg_catalog.aclexplode(coalesce(p.proacl, pg_catalog.acldefault('f', p.proowner))) x
     WHERE x.grantee = 0
    UNION ALL
    -- D7: the content insert trigger calls content.anchor_class_id with the caller's rights, through PUBLIC's EXECUTE.
    SELECT 'lp_api cannot EXECUTE content.anchor_class_id (PUBLIC EXECUTE was revoked; an explicit grant needs a decision)'
     WHERE EXISTS (SELECT 1 FROM api)
       AND to_regprocedure('content.anchor_class_id(text, uuid, uuid, uuid, uuid, uuid)') IS NOT NULL
       AND NOT pg_catalog.has_function_privilege('lp_api', 'content.anchor_class_id(text, uuid, uuid, uuid, uuid, uuid)', 'EXECUTE')
    UNION ALL
    SELECT 'function content.anchor_class_id(text, uuid, uuid, uuid, uuid, uuid) is missing'
     WHERE to_regprocedure('content.anchor_class_id(text, uuid, uuid, uuid, uuid, uuid)') IS NULL
    UNION ALL
    -- After granting: every expected privilege is present and not grantable.
    SELECT format('missing: %s on %s.%s.%s', e.privilege, e.schema_name, e.table_name, e.column_name)
      FROM expected e
     WHERE complete AND NOT EXISTS (SELECT 1 FROM column_acl ca
                                     WHERE ca.nspname = e.schema_name AND ca.relname = e.table_name AND ca.attname = e.column_name
                                       AND ca.privilege_type = e.privilege AND ca.grantee = (SELECT oid FROM api)
                                       AND NOT ca.is_grantable)
    UNION ALL
    SELECT format('missing: %s on %s.%s', t.privilege, t.schema_name, t.table_name)
      FROM expected_table t
     WHERE complete AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
                                     CROSS JOIN LATERAL pg_catalog.aclexplode(c.relacl) x
                                     WHERE n.nspname = t.schema_name AND c.relname = t.table_name
                                       AND x.grantee = (SELECT oid FROM api) AND x.privilege_type = t.privilege
                                       AND NOT x.is_grantable)
    UNION ALL
    SELECT format('missing: USAGE on schema %s', g.name) FROM granted_schema g
     WHERE complete AND NOT pg_catalog.has_schema_privilege('lp_api', g.name, 'USAGE')
    UNION ALL
    SELECT format('missing: EXECUTE on function %s', e.signature)
      FROM executes e
     WHERE complete AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_proc p CROSS JOIN LATERAL pg_catalog.aclexplode(p.proacl) x
                                     WHERE p.oid = e.oid AND x.grantee = (SELECT oid FROM api)
                                       AND x.privilege_type = 'EXECUTE' AND NOT x.is_grantable)
    UNION ALL
    SELECT format('missing: CONNECT on database %s', current_database())
     WHERE complete AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_database d CROSS JOIN LATERAL pg_catalog.aclexplode(d.datacl) x
                                     WHERE d.datname = current_database() AND x.grantee = (SELECT oid FROM api)
                                       AND x.privilege_type = 'CONNECT')
$violations$;

-- 1. Refuse an unexpected existing state before changing anything.
DO $precheck$
DECLARE
    found text;
BEGIN
    SELECT string_agg(v, '; ' ORDER BY v) INTO found FROM pg_temp.lp_api_violations(false) v;
    IF found IS NOT NULL THEN
        RAISE EXCEPTION 'grant-m1-api: the existing state differs from the proposed model; nothing was changed. Review: %', found;
    END IF;
END
$precheck$;

-- 2. The grants. CONNECT explicitly, so the API still connects if PUBLIC's default CONNECT is revoked later.
DO $connect$
BEGIN
    EXECUTE format('GRANT CONNECT ON DATABASE %I TO lp_api', current_database());
END
$connect$;

GRANT USAGE ON SCHEMA platform, identity, audit, academic, content, notification, assessment, student_tools TO lp_api;

-- OB-61 object tracking: the API's four SECURITY DEFINER functions (no privilege on content.asset_objects itself).
GRANT EXECUTE ON FUNCTION content.reserve_asset_object(text, interval), content.quarantine_asset_object(text),
    content.retire_unwritten_asset_object(text), content.complete_asset_object_release(text) TO lp_api;

-- L3.1 video lessons: the one way a video's status changes (no privilege to update content.videos itself).
GRANT EXECUTE ON FUNCTION content.record_video_status(uuid, text, text, timestamp with time zone, bigint, integer, text, timestamp with time zone) TO lp_api;

-- Column privileges, generated from the single list above (one GRANT per table and privilege; identifiers quoted).
DO $columns$
DECLARE
    item record;
BEGIN
    FOR item IN SELECT * FROM pg_temp.lp_api_expected_groups() LOOP
        EXECUTE format('GRANT %s (%s) ON %I.%I TO lp_api', item.privilege,
                       (SELECT string_agg(format('%I', c), ', ') FROM unnest(item.columns) AS c),
                       item.schema_name, item.table_name);
    END LOOP;
    FOR item IN SELECT * FROM pg_temp.lp_api_expected_tables() LOOP
        EXECUTE format('GRANT %s ON %I.%I TO lp_api', item.privilege, item.schema_name, item.table_name);
    END LOOP;
END
$columns$;

-- 3. Verify: no deviation, and every proposed privilege is present.
DO $postcheck$
DECLARE
    found text;
BEGIN
    SELECT string_agg(v, '; ' ORDER BY v) INTO found FROM pg_temp.lp_api_violations(true) v;
    IF found IS NOT NULL THEN
        RAISE EXCEPTION 'grant-m1-api: verification failed: %', found;
    END IF;
END
$postcheck$;

DROP FUNCTION pg_temp.lp_api_violations(boolean);
DROP FUNCTION pg_temp.lp_api_executes();
DROP FUNCTION pg_temp.lp_api_definer_functions();
DROP FUNCTION pg_temp.lp_api_expected_tables();
DROP FUNCTION pg_temp.lp_api_expected();
DROP FUNCTION pg_temp.lp_api_expected_groups();

COMMIT;
