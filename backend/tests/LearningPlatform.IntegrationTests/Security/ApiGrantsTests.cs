using System.Net;
using LearningPlatform.Application.Identity;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>
/// M1: own PostgreSQL and Redis containers in the proposed least-privilege model: the roles provisioned, every EF Core
/// migration and the Hangfire installer run as lp_migrator with SET ROLE lp_schema_owner, then the PROPOSED API grants
/// (database/scripts/roles/grant-m1-api.PROPOSED.sql); the API host connects as <c>lp_api</c>. A second database,
/// <see cref="Template"/>, is prepared the same way WITHOUT the API grants, for the script's own tests. Everything is
/// disposable; nothing here is approved for any real environment.
/// </summary>
public class LeastPrivilegeApiFactory : ContainersApiFactory
{
    public const string Template = "m1_template";

    protected override bool ApiConnectsAsLpApi => true;

    public string Superuser => new NpgsqlConnectionStringBuilder(PostgresConnectionString).Username!;

    /// <summary>The API's database (the one the host uses).</summary>
    public string Database => new NpgsqlConnectionStringBuilder(PostgresConnectionString).Database!;

    /// <summary>lp_api without pooling, for one-off probes (the same credentials as the host's).</summary>
    public string ApiProbeConnectionString => new NpgsqlConnectionStringBuilder(ApiConnectionString) { Pooling = false }.ConnectionString;

    /// <summary>The container's superuser without pooling, for transactional probes (SET LOCAL ROLE is rolled back).</summary>
    public string SuperuserProbeConnectionString => new NpgsqlConnectionStringBuilder(PostgresConnectionString) { Pooling = false }.ConnectionString;

    protected override async Task OnMigratedAsync()
    {
        var superuser = PostgresConnectionString;
        HangfireScripts.CreateDatabase(superuser, Template);
        await HangfireScripts.MigrateAsSchemaOwnerAndInstallAsync(PostgresContainer, superuser, Template);
    }
}

/// <summary>
/// M1, the API's least-privilege database grants (PROPOSED / NOT APPROVED FOR DEPLOYMENT;
/// database/scripts/roles/grant-m1-api.PROPOSED.sql), against a real database whose API host connects as <c>lp_api</c>:
/// <list type="bullet">
/// <item>the exact privilege inventory (column level, twenty-four table-level DELETEs, eight schemas, CONNECT) and nothing else: no
/// sequence, function, default, Hangfire, migration-history, user_claims or user_logins privilege, no grant option;</item>
/// <item>the non-obvious requirements, measured: xmin as a column privilege, identity-column inserts without a sequence
/// privilege, INSERT ... ON CONFLICT's conflict-key and WHERE columns, generated-column read-back, the content triggers
/// running with lp_api's rights (including PUBLIC's EXECUTE on content.anchor_class_id), each necessary;</item>
/// <item>every forbidden statement is refused with 42501 (writes, deletes, TRUNCATE including the audit log, DDL, row locks
/// on roles and classes, payload reads, the owner role);</item>
/// <item>the script refuses (changing nothing) every unexpected starting state, is idempotent, ignores a hostile
/// search_path and coexists with the Worker script in either order.</item>
/// </list>
/// The positive side, every API operation working with exactly these grants, is the whole integration suite run with
/// <see cref="ContainersApiFactory.ApiRoleVariable"/> = lp_api (backend-architecture.md section 8.1.15).
/// Probes run in a transaction that is always rolled back: as the container's superuser, optionally seeding or revoking
/// first, then <c>SET LOCAL ROLE lp_api</c> (privileges are checked against the current role, triggers run as it).
/// </summary>
public sealed class ApiGrantsTests(LeastPrivilegeApiFactory factory) : IClassFixture<LeastPrivilegeApiFactory>
{
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);
    private static readonly Guid Edition = AcademicReferenceData.InitialEditionId;

    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    /// <summary>
    /// The proposed inventory, written out independently of the script: "schema.table PRIVILEGE" and its columns. Every
    /// line names the code path that needs it in backend-architecture.md section 8.1.15.
    /// </summary>
    private static readonly (string Table, string Privilege, string Columns)[] ExpectedGroups =
    [
        ("platform.data_protection_keys", "SELECT", "id friendly_name xml"),
        ("platform.data_protection_keys", "INSERT", "friendly_name xml"),
        ("platform.languages", "SELECT", "code english_name native_name is_enabled sort_order"),
        ("platform.settings", "SELECT", "key value updated_at"),
        ("platform.settings", "INSERT", "key value updated_at updated_by"),
        ("platform.settings", "UPDATE", "value updated_at updated_by"),
        ("identity.users", "SELECT", UserColumns + " id has_password"),
        ("identity.users", "INSERT", UserColumns + " id"),
        ("identity.users", "UPDATE", UserColumns),
        ("identity.roles", "SELECT", "id name"),
        ("identity.permissions", "SELECT", "id code description group is_delegable"),
        ("identity.permission_role_eligibility", "SELECT", "permission_id role_id"),
        ("identity.role_permissions", "SELECT", "role_id permission_id is_delegable"),
        ("identity.role_permissions", "INSERT", "role_id permission_id"),
        ("identity.sessions", "SELECT", SessionColumns),
        ("identity.sessions", "INSERT", SessionColumns),
        ("identity.sessions", "UPDATE", "expires_at last_seen_at revoked_at revoked_reason"),
        ("identity.refresh_tokens", "SELECT", RefreshTokenColumns),
        ("identity.refresh_tokens", "INSERT", RefreshTokenColumns),
        ("identity.refresh_tokens", "UPDATE", "consumed_at replaced_by_id"),
        ("identity.account_tokens", "SELECT", "token_hash purpose user_id consumed_at expires_at"),
        ("identity.account_tokens", "INSERT", "id consumed_at created_at expires_at purpose token_hash user_id"),
        ("identity.account_tokens", "UPDATE", "consumed_at"),
        ("identity.two_factor_challenges", "SELECT", "id consumed_at expires_at pending_secret purpose security_stamp_hash token_hash user_id"),
        ("identity.two_factor_challenges", "INSERT", "id consumed_at created_at expires_at pending_secret purpose security_stamp_hash token_hash user_id"),
        ("identity.two_factor_challenges", "UPDATE", "consumed_at"),
        ("identity.recovery_codes", "SELECT", "user_id code_hash consumed_at"),
        ("identity.recovery_codes", "INSERT", "id code_hash consumed_at created_at user_id"),
        ("identity.recovery_codes", "UPDATE", "consumed_at"),
        ("identity.user_tokens", "SELECT", "user_id login_provider name value"),
        ("identity.user_tokens", "INSERT", "user_id login_provider name value"),
        ("identity.user_tokens", "UPDATE", "value"),
        ("identity.user_class_access", "SELECT", "user_id class_id granted_at granted_by role_id"),
        ("identity.user_class_access", "INSERT", "user_id class_id granted_at granted_by role_id"),
        ("identity.student_class_access", "SELECT", "student_user_id class_id approved_at approved_by revoked_at revoked_by role_id status"),
        ("identity.student_class_access", "INSERT", "student_user_id class_id approved_at approved_by revoked_at revoked_by status"),
        ("identity.student_class_access", "UPDATE", "approved_at approved_by revoked_at revoked_by status"),
        ("identity.student_profiles", "SELECT", "user_id created_at created_by created_by_user_id declared_class_id primary_class_access_status primary_class_id updated_at updated_by"),
        ("identity.student_profiles", "UPDATE", "primary_class_id updated_at updated_by"),
        ("audit.audit_logs", "SELECT", AuditColumns),
        ("audit.audit_logs", "INSERT", AuditColumns),
        ("academic.classes", "SELECT", "id grade"),
        ("academic.curriculum_editions", "SELECT", "id board code created_at created_by is_provisional label official_title official_year primary_language_code status stream updated_at updated_by"),
        ("academic.subjects", "SELECT", "id class_id code edition_id " + NodeColumns + " xmin"),
        ("academic.subjects", "INSERT", "id class_id code edition_id " + NodeColumns),
        ("academic.subjects", "UPDATE", "code " + NodeUpdateColumns),
        ("academic.chapters", "SELECT", "id subject_id " + NodeColumns + " xmin"),
        ("academic.chapters", "INSERT", "id subject_id " + NodeColumns),
        ("academic.chapters", "UPDATE", NodeUpdateColumns),
        ("academic.topics", "SELECT", "id chapter_id " + NodeColumns + " xmin"),
        ("academic.topics", "INSERT", "id chapter_id " + NodeColumns),
        ("academic.topics", "UPDATE", NodeUpdateColumns),
        ("academic.subtopics", "SELECT", "id topic_id " + NodeColumns + " xmin"),
        ("academic.subtopics", "INSERT", "id topic_id " + NodeColumns),
        ("academic.subtopics", "UPDATE", NodeUpdateColumns),
        ("academic.subject_translations", "SELECT", "subject_id " + TranslationColumns + " xmin"),
        ("academic.subject_translations", "INSERT", "subject_id " + TranslationColumns),
        ("academic.subject_translations", "UPDATE", "description name updated_at updated_by"),
        ("academic.chapter_translations", "SELECT", "chapter_id " + TranslationColumns + " xmin"),
        ("academic.chapter_translations", "INSERT", "chapter_id " + TranslationColumns),
        ("academic.chapter_translations", "UPDATE", "description name updated_at updated_by"),
        ("academic.topic_translations", "SELECT", "topic_id " + TranslationColumns + " xmin"),
        ("academic.topic_translations", "INSERT", "topic_id " + TranslationColumns),
        ("academic.topic_translations", "UPDATE", "description name updated_at updated_by"),
        ("academic.subtopic_translations", "SELECT", "subtopic_id " + TranslationColumns + " xmin"),
        ("academic.subtopic_translations", "INSERT", "subtopic_id " + TranslationColumns),
        ("academic.subtopic_translations", "UPDATE", "description name updated_at updated_by"),
        ("academic.subject_groups", "SELECT", "subject_id group_code"),
        ("academic.subject_groups", "INSERT", "subject_id group_code"),
        ("content.items", "SELECT", "id anchor_kind archived_at archived_by chapter_id class_id content_type created_at created_by is_preview published_state published_version_id status subject_id subtopic_id topic_id sort_order xmin"),
        ("content.items", "INSERT", "id class_id anchor_kind subject_id chapter_id topic_id subtopic_id content_type status created_by created_at"),
        ("content.items", "UPDATE", "status archived_by archived_at published_version_id is_preview sort_order"),
        ("content.versions", "SELECT", "id approval_decision_id approval_kind archived_at archived_by author_id created_at item_id number published_at required_language_code restore_decision_id restore_kind retracted_at revision_decision_id revision_kind source_version_id state submitted_at superseded_at withdrawal_reason withdrawal_reason_category withdrawn_at withdrawn_by kind xmin"),
        ("content.versions", "INSERT", "id item_id number state author_id source_version_id created_at kind"),
        ("content.versions", "UPDATE", "state submitted_at required_language_code retracted_at revision_decision_id superseded_at published_at approval_decision_id restore_decision_id withdrawn_by withdrawn_at withdrawal_reason_category withdrawal_reason archived_by archived_at kind"),
        ("content.version_decisions", "SELECT", "id actor_id author_id created_at kind text version_id"),
        ("content.version_decisions", "INSERT", "id actor_id author_id created_at kind text version_id"),
        ("content.text_note_translations", "SELECT", "version_id language_code body created_at title updated_at"),
        ("content.text_note_translations", "INSERT", "version_id language_code title body created_at"),
        ("content.text_note_translations", "UPDATE", "title body updated_at"),
        ("content.version_assets", "SELECT", AssetColumns),
        ("content.version_assets", "INSERT", AssetColumns),
        ("content.question_details", "SELECT", "version_id difficulty tags created_at updated_at"),
        ("content.question_details", "INSERT", "version_id difficulty tags created_at"),
        ("content.question_details", "UPDATE", "difficulty tags updated_at"),
        ("content.question_options", "SELECT", "id version_id position is_correct"),
        ("content.question_options", "INSERT", "id version_id position is_correct"),
        ("content.question_option_translations", "SELECT", "option_id version_id language_code text"),
        ("content.question_option_translations", "INSERT", "option_id version_id language_code text"),
        ("content.question_explanations", "SELECT", "version_id language_code text"),
        ("content.question_explanations", "INSERT", "version_id language_code text"),
        ("content.cq_parts", "SELECT", "id version_id position marks"),
        ("content.cq_parts", "INSERT", "id version_id position marks"),
        ("content.cq_part_prompts", "SELECT", "part_id version_id language_code text"),
        ("content.cq_part_prompts", "INSERT", "part_id version_id language_code text"),
        ("content.cq_part_answers", "SELECT", "part_id version_id language_code model_answer marking_guide"),
        ("content.cq_part_answers", "INSERT", "part_id version_id language_code model_answer marking_guide"),
        ("content.videos", "SELECT", "id item_id version_id provider_video_id status failure_code max_bytes max_duration_seconds size_bytes duration_seconds upload_expires_at created_at status_changed_at ready_at"),
        ("content.videos", "INSERT", "id item_id version_id class_id status max_bytes max_duration_seconds created_by created_at status_changed_at"),
        ("content.version_videos", "SELECT", "version_id video_id"),
        ("content.version_videos", "INSERT", "version_id video_id linked_at"),
        ("assessment.quizzes", "SELECT", "id class_id anchor_kind subject_id chapter_id topic_id subtopic_id status is_preview created_by created_at updated_at published_at published_by archived_at xmin"),
        ("assessment.quizzes", "INSERT", "id class_id anchor_kind subject_id chapter_id topic_id subtopic_id status created_by created_at"),
        ("assessment.quizzes", "UPDATE", "status is_preview updated_at published_at published_by archived_at"),
        ("assessment.quiz_translations", "SELECT", "quiz_id language_code title description"),
        ("assessment.quiz_translations", "INSERT", "quiz_id language_code title description"),
        ("assessment.quiz_rules", "SELECT", "quiz_id position difficulty question_count"),
        ("assessment.quiz_rules", "INSERT", "quiz_id position difficulty question_count"),
        ("assessment.quiz_attempts", "SELECT", "id quiz_id student_id class_id status question_count correct_count started_at submitted_at"),
        ("assessment.quiz_attempts", "INSERT", "id quiz_id student_id class_id status question_count started_at"),
        ("assessment.quiz_attempts", "UPDATE", "status correct_count submitted_at"),
        ("assessment.attempt_questions", "SELECT", "attempt_id position item_id version_id option_order selected_option_ids is_correct"),
        ("assessment.attempt_questions", "INSERT", "attempt_id position item_id version_id option_order"),
        ("assessment.attempt_questions", "UPDATE", "selected_option_ids is_correct"),
        ("assessment.tests", "SELECT", "id class_id anchor_kind subject_id chapter_id topic_id subtopic_id status is_preview duration_minutes opens_at closes_at max_attempts created_by created_at updated_at published_at published_by archived_at xmin"),
        ("assessment.tests", "INSERT", "id class_id anchor_kind subject_id chapter_id topic_id subtopic_id status duration_minutes opens_at closes_at max_attempts created_by created_at"),
        ("assessment.tests", "UPDATE", "status is_preview duration_minutes opens_at closes_at max_attempts updated_at published_at published_by archived_at"),
        ("assessment.test_translations", "SELECT", "test_id language_code title description"),
        ("assessment.test_translations", "INSERT", "test_id language_code title description"),
        ("assessment.test_questions", "SELECT", "test_id position item_id version_id"),
        ("assessment.test_questions", "INSERT", "test_id position item_id"),
        ("assessment.test_questions", "UPDATE", "version_id"),
        ("assessment.reserved_questions", "SELECT", "item_id is_reserved changed_by changed_at"),
        ("assessment.reserved_questions", "INSERT", "item_id is_reserved changed_by changed_at"),
        ("assessment.reserved_questions", "UPDATE", "is_reserved changed_by changed_at"),
        ("assessment.test_attempts", "SELECT", "id test_id student_id class_id attempt_number status question_count correct_count started_at deadline_at finished_at"),
        ("assessment.test_attempts", "INSERT", "id test_id student_id class_id attempt_number status question_count started_at deadline_at"),
        ("assessment.test_attempts", "UPDATE", "status correct_count finished_at"),
        ("assessment.test_attempt_answers", "SELECT", "attempt_id position test_id question_position version_id option_order selected_option_ids is_correct"),
        ("assessment.test_attempt_answers", "INSERT", "attempt_id position test_id question_position version_id option_order"),
        ("assessment.test_attempt_answers", "UPDATE", "selected_option_ids is_correct"),
        ("assessment.test_attempt_cq_parts", "SELECT", "attempt_id position part_id version_id part_position max_marks answer_text answered_at marks comment graded_by graded_at"),
        ("assessment.test_attempt_cq_parts", "INSERT", "attempt_id position part_id version_id part_position max_marks"),
        ("assessment.test_attempt_cq_parts", "UPDATE", "answer_text answered_at marks comment graded_by graded_at"),
        ("assessment.test_attempt_graders", "SELECT", "attempt_id grader_id changed_at xmin"),
        ("assessment.test_attempt_graders", "INSERT", "attempt_id grader_id changed_at"),
        ("assessment.test_attempt_graders", "UPDATE", "grader_id changed_at"),
        ("assessment.test_result_releases", "SELECT", "test_id released_by released_at"),
        ("assessment.test_result_releases", "INSERT", "test_id released_by released_at"),
        ("assessment.revision_attempts", "SELECT", "id student_id class_id status question_count correct_count started_at submitted_at"),
        ("assessment.revision_attempts", "INSERT", "id student_id class_id status question_count started_at"),
        ("assessment.revision_attempts", "UPDATE", "status correct_count submitted_at"),
        ("assessment.revision_attempt_questions", "SELECT", "attempt_id position item_id version_id option_order selected_option_ids is_correct"),
        ("assessment.revision_attempt_questions", "INSERT", "attempt_id position item_id version_id option_order"),
        ("assessment.revision_attempt_questions", "UPDATE", "selected_option_ids is_correct"),
        ("student_tools.bookmarks", "SELECT", "id student_id target_kind content_item_id quiz_id test_id class_id created_at"),
        ("student_tools.bookmarks", "INSERT", "id student_id target_kind content_item_id quiz_id test_id class_id created_at"),
        ("student_tools.notes", "SELECT", "id student_id content_item_id class_id body version created_at updated_at"),
        ("student_tools.notes", "INSERT", "id student_id content_item_id class_id body version created_at updated_at"),
        ("student_tools.notes", "UPDATE", "body version updated_at"),
        ("notification.outbox_messages", "SELECT", "recipient_user_id kind status created_at"),
        ("notification.outbox_messages", "INSERT", "id kind recipient_user_id protected_payload status created_at expires_at status_changed_at next_attempt_at attempts lease_until claim_id"),
        ("notification.outbox_messages", "UPDATE", "status protected_payload lease_until claim_id status_changed_at"),
    ];

    /// <summary>The twenty-four tables whose rows the API really deletes (the only table-level privileges).</summary>
    private static readonly string[] DeleteTables =
    [
        "assessment.quiz_rules", "assessment.quiz_translations", "assessment.test_questions", "assessment.test_translations", "content.question_explanations", "content.question_option_translations",
        "content.question_options", "content.cq_parts", "content.cq_part_prompts", "content.cq_part_answers", "academic.chapter_translations", "academic.subject_groups", "academic.subject_translations", "academic.subtopic_translations",
        "academic.topic_translations", "content.text_note_translations", "content.version_assets", "content.version_videos", "identity.recovery_codes", "identity.role_permissions",
        "identity.user_class_access", "identity.user_tokens", "student_tools.bookmarks", "student_tools.notes",
    ];

    private const string UserColumns = "access_failed_count concurrency_stamp created_at created_by deleted_at deleted_by email "
        + "email_confirmed full_name is_deleted last_login_at lockout_enabled lockout_end normalized_email normalized_user_name "
        + "password_hash phone_number phone_number_confirmed preferred_language_code role_id security_stamp status status_changed_at "
        + "status_reason suspended_until two_factor_enabled two_factor_last_time_step updated_at updated_by user_name";

    private const string SessionColumns = "id created_at expires_at ip_address last_seen_at mfa_verified revoked_at revoked_reason security_stamp_hash user_agent user_id";
    private const string RefreshTokenColumns = "id consumed_at created_at expires_at replaced_by_id session_id token_hash";
    private const string AuditColumns = "id action actor_role actor_user_id changes correlation_id entity_id entity_type ip_address metadata occurred_at outcome user_agent";
    private const string NodeColumns = "created_at created_by deleted_at deleted_by display_order first_published_at is_deleted published_at status updated_at updated_by";
    private const string NodeUpdateColumns = "deleted_at deleted_by display_order first_published_at is_deleted published_at status updated_at updated_by";
    private const string AssetColumns = "id version_id kind file_name size_bytes sha256 storage_key created_by created_at";
    private const string TranslationColumns = "language_code created_at created_by description name updated_at updated_by";

    private static IEnumerable<string> ExpectedColumnPrivileges => ExpectedGroups.SelectMany(group =>
        group.Columns.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(column => $"{group.Table}.{column} {group.Privilege}"));

    /// <summary>Every column privilege of lp_api, system columns included, in every schema.</summary>
    private const string LpApiColumnPrivileges = """
        SELECT n.nspname || '.' || c.relname || '.' || a.attname || ' ' || x.privilege_type
               || CASE WHEN x.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END
          FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace
         CROSS JOIN LATERAL aclexplode(a.attacl) x
         WHERE x.grantee = 'lp_api'::regrole
        """;

    /// <summary>Every ACL entry of lp_api other than columns (database, schemas, relations incl. sequences, functions, types, defaults).</summary>
    private const string LpApiOtherPrivileges = """
        SELECT 'db ' || x.privilege_type FROM pg_database d CROSS JOIN LATERAL aclexplode(d.datacl) x
         WHERE d.datname = current_database() AND x.grantee = 'lp_api'::regrole
        UNION ALL
        SELECT 'schema ' || n.nspname || ' ' || x.privilege_type FROM pg_namespace n CROSS JOIN LATERAL aclexplode(n.nspacl) x
         WHERE x.grantee = 'lp_api'::regrole
        UNION ALL
        SELECT 'rel ' || c.oid::regclass::text || ' ' || c.relkind::text || ' ' || x.privilege_type
               || CASE WHEN x.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END
          FROM pg_class c CROSS JOIN LATERAL aclexplode(c.relacl) x WHERE x.grantee = 'lp_api'::regrole
        UNION ALL
        SELECT 'fn ' || p.oid::regprocedure::text || ' ' || x.privilege_type FROM pg_proc p CROSS JOIN LATERAL aclexplode(p.proacl) x
         WHERE x.grantee = 'lp_api'::regrole
        UNION ALL
        SELECT 'type ' || t.oid::regtype::text || ' ' || x.privilege_type FROM pg_type t CROSS JOIN LATERAL aclexplode(t.typacl) x
         WHERE x.grantee = 'lp_api'::regrole
        UNION ALL
        SELECT 'default ' || d.defaclobjtype::text || ' ' || x.privilege_type FROM pg_default_acl d CROSS JOIN LATERAL aclexplode(d.defaclacl) x
         WHERE x.grantee = 'lp_api'::regrole OR d.defaclrole = 'lp_api'::regrole
        UNION ALL
        SELECT 'member ' || pg_get_userbyid(m.roleid) || ' ' || pg_get_userbyid(m.member) FROM pg_auth_members m
         WHERE m.member = 'lp_api'::regrole OR m.roleid = 'lp_api'::regrole
        ORDER BY 1
        """;

    /// <summary>OB-61: lp_api's function privileges (reserve, quarantine, retire an unwritten key, complete a release; L3.1: record a video's status); never grantable.</summary>
    private static readonly string[] ApiFunctionPrivileges =
    [
        "content.complete_asset_object_release(text) EXECUTE",
        "content.quarantine_asset_object(text) EXECUTE",
        "content.reserve_asset_object(text,interval) EXECUTE",
        "content.retire_unwritten_asset_object(text) EXECUTE",
        "content.record_video_status(uuid,text,text,timestamp with time zone,bigint,integer,text,timestamp with time zone) EXECUTE",
    ];

    // ------------------------------------------------------------------ the exact inventory

    [Fact]
    public void Inventory_IsExactlyTheProposedColumnSet_TenTableLevelDeletes_SixSchemasAndConnect()
    {
        Assert.Equal(
            ExpectedColumnPrivileges.Order(StringComparer.Ordinal),
            _db.Column(LpApiColumnPrivileges).Order(StringComparer.Ordinal));
        Assert.Equal(
            DeleteTables.Select(table => $"rel {table} r DELETE")
                .Concat(["db CONNECT", "schema academic USAGE", "schema assessment USAGE", "schema audit USAGE", "schema content USAGE",
                         "schema identity USAGE", "schema notification USAGE", "schema platform USAGE", "schema student_tools USAGE"])
                .Concat(ApiFunctionPrivileges.Select(function => $"fn {function}"))
                .Order(StringComparer.Ordinal),
            _db.Column(LpApiOtherPrivileges).Order(StringComparer.Ordinal));

        // The same through PostgreSQL's own privilege functions: no table-level read or write anywhere, no grant option.
        Assert.Equal("0", _db.Single("""
            SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
             WHERE n.nspname NOT IN ('pg_catalog', 'information_schema') AND c.relkind IN ('r', 'v', 'm', 'p', 'f')
               AND (has_table_privilege('lp_api', c.oid, 'SELECT') OR has_table_privilege('lp_api', c.oid, 'INSERT')
                    OR has_table_privilege('lp_api', c.oid, 'UPDATE') OR has_table_privilege('lp_api', c.oid, 'TRUNCATE')
                    OR has_table_privilege('lp_api', c.oid, 'REFERENCES') OR has_table_privilege('lp_api', c.oid, 'TRIGGER'))
            """));
        Assert.Equal("False", _db.Single("SELECT rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls FROM pg_roles WHERE rolname = 'lp_api'"));
    }

    [Fact]
    public void Inventory_EveryDeleteTableIsReallyDeletedFrom_AndNoOtherTableCanBe()
    {
        Assert.Equal(24, DeleteTables.Length);
        foreach (var table in GrantedTables())
        {
            var expected = DeleteTables.Contains(table) ? "True" : "False";
            Assert.Equal($"{table} {expected}", $"{table} {_db.Single($"SELECT has_table_privilege('lp_api', '{table}', 'DELETE')")}");
        }
    }

    [Fact]
    public void Inventory_StudentProfiles_NoInsert_AndNoDeclaredClassWrite()
    {
        Assert.Equal("False", _db.Single("SELECT has_any_column_privilege('lp_api', 'identity.student_profiles', 'INSERT')"));
        Assert.Equal("False", _db.Single("SELECT has_column_privilege('lp_api', 'identity.student_profiles', 'declared_class_id', 'UPDATE')"));
        Assert.Equal("42501", AsApi($"INSERT INTO identity.student_profiles (user_id, created_by_user_id) VALUES ('{Guid.NewGuid()}', '{Guid.NewGuid()}')"));
        Assert.Equal("42501", AsApi($"UPDATE identity.student_profiles SET declared_class_id = '{Class6}'"));
    }

    // ------------------------------------------------------------------ sequences, identity columns, xmin

    [Fact]
    public void Sequences_LpApiHasNone_AndTheIdentityColumnInsertNeedsNone()
    {
        Assert.Equal("0", _db.Single("""
            SELECT count(*) FROM pg_class c WHERE c.relkind = 'S'
               AND (has_sequence_privilege('lp_api', c.oid, 'USAGE') OR has_sequence_privilege('lp_api', c.oid, 'SELECT')
                    OR has_sequence_privilege('lp_api', c.oid, 'UPDATE'))
            """));
        var sequence = _db.Single("SELECT pg_get_serial_sequence('platform.data_protection_keys', 'id')");
        Assert.Equal("d", _db.Single("SELECT attidentity::text FROM pg_attribute WHERE attrelid = 'platform.data_protection_keys'::regclass AND attname = 'id'"));

        // The framework's key insert (EF Core omits the IDENTITY id and reads it back).
        Assert.Null(AsApi("INSERT INTO platform.data_protection_keys (friendly_name, xml) VALUES ('m1-probe', '<key/>') RETURNING id"));
        Assert.Equal("42501", AsApi($"SELECT nextval('{sequence}')"));
        Assert.Equal("42501", AsApi($"SELECT last_value FROM {sequence}"));
        Assert.Equal("42501", AsApi("INSERT INTO platform.data_protection_keys (friendly_name, xml) VALUES ('m1-probe', '<key/>') RETURNING id",
            revoke: "REVOKE SELECT (id) ON platform.data_protection_keys FROM lp_api"));
        Assert.Equal("42501", AsApi("INSERT INTO platform.data_protection_keys (friendly_name, xml) VALUES ('m1-probe', '<key/>') RETURNING id",
            revoke: "REVOKE INSERT (xml) ON platform.data_protection_keys FROM lp_api"));
    }

    [Fact]
    public void Xmin_AColumnGrantIsEnough_ForReadsConcurrencyChecksAndReadBack_AndItIsNecessary()
    {
        // D1: column-level SELECT on the system column xmin, no table-level SELECT (no fallback needed).
        Assert.Equal("False", _db.Single("SELECT has_table_privilege('lp_api', 'academic.subjects', 'SELECT')"));
        Assert.Equal("True", _db.Single("SELECT has_column_privilege('lp_api', 'academic.subjects', 'xmin', 'SELECT')"));

        var subject = NewSubjectSql(out var subjectId);
        // EF Core's forms: an entity load, then an update guarded by the token and reading the new one back.
        var update = $"""
            SELECT id, xmin FROM academic.subjects WHERE id = '{subjectId}';
            UPDATE academic.subjects SET display_order = 2, updated_at = now(), updated_by = NULL
             WHERE id = '{subjectId}' AND xmin = (SELECT xmin FROM academic.subjects WHERE id = '{subjectId}') RETURNING xmin;
            """;
        Assert.Null(AsApi(update, setup: subject));
        Assert.Equal("42501", AsApi(update, setup: subject, revoke: "REVOKE SELECT (xmin) ON academic.subjects FROM lp_api"));

        // Only xmin, and only where EF Core maps it: other system columns and other tables are refused.
        Assert.Equal("42501", AsApi("SELECT ctid FROM academic.subjects"));
        Assert.Equal("42501", AsApi("SELECT xmax FROM academic.subjects"));
        Assert.Equal("42501", AsApi("SELECT xmin FROM identity.sessions"));
        Assert.Equal("42501", AsApi("SELECT xmin FROM identity.users"));
    }

    [Fact]
    public void SubjectCode_TheRenameOfUpdateSubjectHandler_NeedsUpdateOnCode()
    {
        var subject = NewSubjectSql(out var subjectId);
        // EF Core's statement for PUT /academic/subjects/{id} with a new code (guarded by the concurrency token).
        var rename = $"""
            UPDATE academic.subjects SET code = 'MZZZZ', updated_at = now(), updated_by = NULL
             WHERE id = '{subjectId}' AND xmin = (SELECT xmin FROM academic.subjects WHERE id = '{subjectId}') RETURNING xmin
            """;
        Assert.Null(AsApi(rename, setup: subject));
        Assert.Equal("42501", AsApi(rename, setup: subject, revoke: "REVOKE UPDATE (code) ON academic.subjects FROM lp_api"));
    }

    // ------------------------------------------------------------------ INSERT ... ON CONFLICT

    public static TheoryData<string, string?> SettingsUpsertRequirements => new()
    {
        // revoke, expected SQLSTATE of the cache-generation rotation (CacheGenerationStore) after it
        { "-- none", null },
        { "REVOKE SELECT (key) ON platform.settings FROM lp_api", "42501" },    // the conflict target
        { "REVOKE INSERT (value) ON platform.settings FROM lp_api", "42501" },
        { "REVOKE INSERT (updated_by) ON platform.settings FROM lp_api", "42501" },
        { "REVOKE UPDATE (value) ON platform.settings FROM lp_api", "42501" },   // DO UPDATE SET
        { "REVOKE UPDATE (updated_at) ON platform.settings FROM lp_api", "42501" },
        { "REVOKE UPDATE (updated_by) ON platform.settings FROM lp_api", "42501" },
        // PostgreSQL checks SELECT on every target column read through EXCLUDED (since the CVE-2017-15099 fix).
        { "REVOKE SELECT (value) ON platform.settings FROM lp_api", "42501" },
        { "REVOKE SELECT (updated_at) ON platform.settings FROM lp_api", "42501" },
        { "REVOKE SELECT (updated_by) ON platform.settings FROM lp_api", null }, // set to NULL, never read
    };

    [Theory]
    [MemberData(nameof(SettingsUpsertRequirements))]
    public void OnConflict_TheSettingsUpsert_NeedsExactlyItsConflictKeyAndWrittenColumns(string revoke, string? expected)
    {
        // CacheGenerationStore.RotateAsync, verbatim apart from the literal values.
        const string rotate = """
            INSERT INTO platform.settings (key, value, updated_at, updated_by)
            VALUES ('m1.probe', '"a"'::jsonb, now(), NULL)
            ON CONFLICT (key) DO UPDATE SET value = EXCLUDED.value, updated_at = EXCLUDED.updated_at, updated_by = NULL
            """;
        var seed = """INSERT INTO platform.settings (key, value, updated_at) VALUES ('m1.probe', '"x"'::jsonb, now())""";
        Assert.Equal(expected, AsApi(rotate, setup: seed, revoke: revoke.StartsWith("--", StringComparison.Ordinal) ? null : revoke));
    }

    [Fact]
    public void OnConflict_TheDoNothingSeed_NeedsTheConflictKey()
    {
        const string seed = """
            INSERT INTO platform.settings (key, value, updated_at, updated_by) VALUES ('m1.seed', '"bn"'::jsonb, now(), NULL)
            ON CONFLICT (key) DO NOTHING
            """;
        Assert.Null(AsApi(seed));
        Assert.Equal("42501", AsApi(seed, revoke: "REVOKE SELECT (key) ON platform.settings FROM lp_api"));
    }

    public static TheoryData<string, string?> TranslationUpsertRequirements => new()
    {
        { "-- none", null },
        { "REVOKE SELECT (version_id) ON content.text_note_translations FROM lp_api", "42501" },    // conflict target
        { "REVOKE SELECT (language_code) ON content.text_note_translations FROM lp_api", "42501" }, // conflict target
        { "REVOKE SELECT (title) ON content.text_note_translations FROM lp_api", "42501" },         // DO UPDATE ... WHERE, EXCLUDED
        { "REVOKE SELECT (body) ON content.text_note_translations FROM lp_api", "42501" },
        { "REVOKE UPDATE (updated_at) ON content.text_note_translations FROM lp_api", "42501" },
        { "REVOKE UPDATE (title) ON content.text_note_translations FROM lp_api", "42501" },
        // The trigger (translations only while the version is a Draft) reads the version FOR SHARE as lp_api, which needs
        // UPDATE on at least one column of content.versions (L2.1: kind is one of them).
        { "REVOKE SELECT (state) ON content.versions FROM lp_api", "42501" },
        { "REVOKE UPDATE (state, submitted_at, required_language_code, retracted_at, revision_decision_id, superseded_at, published_at, approval_decision_id, restore_decision_id, withdrawn_by, withdrawn_at, withdrawal_reason_category, withdrawal_reason, archived_by, archived_at, kind) ON content.versions FROM lp_api", "42501" },
    };

    [Theory]
    [MemberData(nameof(TranslationUpsertRequirements))]
    public async Task OnConflict_TheDraftTranslationUpsert_NeedsItsConflictKeyWhereAndTriggerColumns(string revoke, string? expected)
    {
        var author = await TestAccounts.CreateAsync(factory);
        var setup = NewDraftVersionSql(author.Id, out var versionId) + $"""
            INSERT INTO content.text_note_translations (version_id, language_code, title, body, created_at)
            VALUES ('{versionId}', 'bn', 'old', 'old', now());
            """;
        // ContentItemRepository.ReplaceTranslationsAsync, verbatim apart from the literal values.
        var upsert = $"""
            INSERT INTO content.text_note_translations (version_id, language_code, title, body, created_at)
            VALUES ('{versionId}', 'bn', 'new', 'new', now())
            ON CONFLICT (version_id, language_code) DO UPDATE SET title = EXCLUDED.title, body = EXCLUDED.body, updated_at = now()
            WHERE content.text_note_translations.title IS DISTINCT FROM EXCLUDED.title
               OR content.text_note_translations.body IS DISTINCT FROM EXCLUDED.body
            """;
        Assert.Equal(expected, AsApi(upsert, setup: setup, revoke: revoke.StartsWith("--", StringComparison.Ordinal) ? null : revoke));
    }

    // ------------------------------------------------------------------ generated columns read back

    [Fact]
    public async Task GeneratedColumns_AreReadBackAfterWrites_AndTheirSelectIsNecessary()
    {
        var account = await TestAccounts.CreateAsync(factory);

        // identity.users.has_password (M1 of G1-6a): EF Core's update of a user (Identity's store, concurrency stamp)
        // reads the generated value back.
        var userUpdate = $"""
            UPDATE identity.users SET full_name = full_name, concurrency_stamp = 'm1'
             WHERE id = '{account.Id}' AND concurrency_stamp = (SELECT concurrency_stamp FROM identity.users WHERE id = '{account.Id}')
             RETURNING has_password
            """;
        Assert.Null(AsApi(userUpdate));
        Assert.Equal("42501", AsApi(userUpdate, revoke: "REVOKE SELECT (has_password) ON identity.users FROM lp_api"));
        Assert.Equal("True", _db.Single($"SELECT has_password FROM identity.users WHERE id = '{account.Id}'"));

        // identity.role_permissions.is_delegable: a granted mapping is read back (S2.1c), deleted by its key.
        var (role, permission) = EligiblePair();
        var regrant = $"""
            DELETE FROM identity.role_permissions WHERE role_id = '{role}' AND permission_id = '{permission}';
            INSERT INTO identity.role_permissions (role_id, permission_id) VALUES ('{role}', '{permission}') RETURNING is_delegable;
            """;
        Assert.Null(AsApi(regrant));
        Assert.Equal("42501", AsApi(regrant, revoke: "REVOKE SELECT (is_delegable) ON identity.role_permissions FROM lp_api"));

        // The generated columns can never be written, whoever asks.
        Assert.Equal("428C9", AsApi($"UPDATE identity.users SET has_password = false WHERE id = '{account.Id}'"));
    }

    // ------------------------------------------------------------------ Identity tables the API never uses

    [Fact]
    public void UserClaimsAndUserLogins_AreUnreachable()
    {
        foreach (var table in new[] { "identity.user_claims", "identity.user_logins" })
        {
            foreach (var privilege in new[] { "SELECT", "INSERT", "UPDATE", "DELETE", "TRUNCATE", "REFERENCES", "TRIGGER" })
            {
                Assert.Equal($"{table} {privilege} False", $"{table} {privilege} {_db.Single($"SELECT has_table_privilege('lp_api', '{table}', '{privilege}') OR has_any_column_privilege('lp_api', '{table}', '{(privilege is "SELECT" or "INSERT" or "UPDATE" or "REFERENCES" ? privilege : "SELECT")}')")}");
            }
        }

        Assert.Equal("42501", AsApi("SELECT 1 FROM identity.user_claims"));
        Assert.Equal("42501", AsApi("SELECT 1 FROM identity.user_logins"));
        Assert.Equal("42501", AsApi($"INSERT INTO identity.user_logins (login_provider, provider_key, user_id) VALUES ('x', 'y', '{Guid.NewGuid()}')"));
    }

    // ------------------------------------------------------------------ audit: append-only (D9)

    [Fact]
    public void Audit_LpApiAppendsAndReads_ButCannotUpdateDeleteOrTruncate()
    {
        var insert = $"""
            INSERT INTO audit.audit_logs (id, occurred_at, action, outcome, actor_user_id, actor_role, entity_type, entity_id,
                                          ip_address, user_agent, correlation_id, changes, metadata)
            VALUES ('{Guid.NewGuid()}', now(), 'm1.probe', 'Success', NULL, NULL, 'probe', 'probe', NULL, NULL, NULL, NULL, NULL)
            """;
        Assert.Null(AsApi(insert));
        Assert.Null(AsApi("SELECT id, occurred_at, action, outcome, changes, metadata FROM audit.audit_logs ORDER BY occurred_at DESC LIMIT 5"));

        Assert.Equal("42501", AsApi("UPDATE audit.audit_logs SET action = 'x'"));
        Assert.Equal("42501", AsApi("DELETE FROM audit.audit_logs"));
        Assert.Equal("42501", AsApi("TRUNCATE audit.audit_logs"));
        Assert.Equal("False", _db.Single("SELECT has_table_privilege('lp_api', 'audit.audit_logs', 'TRUNCATE')"));
    }

    // ------------------------------------------------------------------ forbidden statements

    public static TheoryData<string, string> ForbiddenStatements => new()
    {
        // Row locks on rows the API never updates (D2: the API's locks there are advisory locks).
        { "row lock on a role", "SELECT id FROM identity.roles FOR UPDATE" },
        { "row lock on a class", "SELECT id FROM academic.classes FOR NO KEY UPDATE" },
        { "share lock on a class", "SELECT id FROM academic.classes FOR KEY SHARE" },
        // Writes to read-only data and to columns the API never writes.
        { "role update", "UPDATE identity.roles SET name = name" },
        { "role description read", "SELECT description FROM identity.roles" },
        { "class update", "UPDATE academic.classes SET grade = grade" },
        { "edition update", "UPDATE academic.curriculum_editions SET status = status" },
        { "language update", "UPDATE platform.languages SET is_enabled = is_enabled" },
        { "permission update", "UPDATE identity.permissions SET code = code" },
        { "permission insert", $"INSERT INTO identity.permissions (id, code, description, \"group\", is_delegable) VALUES ('{Guid.NewGuid()}', 'x.y', 'x', 'x', false)" },
        { "eligibility insert", $"INSERT INTO identity.permission_role_eligibility (permission_id, role_id) VALUES ('{Guid.NewGuid()}', '{Guid.NewGuid()}')" },
        { "user id update", "UPDATE identity.users SET id = id" },
        { "session owner update", "UPDATE identity.sessions SET user_id = user_id" },
        { "session token hash update", "UPDATE identity.sessions SET security_stamp_hash = security_stamp_hash" },
        { "refresh token hash update", "UPDATE identity.refresh_tokens SET token_hash = token_hash" },
        { "account token hash update", "UPDATE identity.account_tokens SET token_hash = token_hash" },
        { "account token id read", "SELECT id FROM identity.account_tokens" },
        { "account token creation read", "SELECT created_at FROM identity.account_tokens" },
        { "recovery code id read", "SELECT id FROM identity.recovery_codes" },
        { "challenge creation read", "SELECT created_at FROM identity.two_factor_challenges" },
        { "settings key update", "UPDATE platform.settings SET key = key" },
        { "key ring update", "UPDATE platform.data_protection_keys SET xml = xml" },
        { "decision update", "UPDATE content.version_decisions SET text = text" },
        { "item class update", "UPDATE content.items SET class_id = class_id" },
        { "subject class update", "UPDATE academic.subjects SET class_id = class_id" },
        { "subject edition update", "UPDATE academic.subjects SET edition_id = edition_id" },
        { "chapter parent update", "UPDATE academic.chapters SET subject_id = subject_id" },
        { "topic parent update", "UPDATE academic.topics SET chapter_id = chapter_id" },
        { "subtopic parent update", "UPDATE academic.subtopics SET topic_id = topic_id" },
        { "translation key update", "UPDATE academic.subject_translations SET language_code = language_code" },
        { "translation creation update", "UPDATE academic.chapter_translations SET created_at = created_at, created_by = created_by" },
        { "version author update", "UPDATE content.versions SET author_id = author_id" },
        { "class access role update", "UPDATE identity.user_class_access SET role_id = role_id" },
        // Deletes outside the twenty-four tables.
        { "user delete", "DELETE FROM identity.users" },
        { "session delete", "DELETE FROM identity.sessions" },
        { "refresh token delete", "DELETE FROM identity.refresh_tokens" },
        { "account token delete", "DELETE FROM identity.account_tokens" },
        { "challenge delete", "DELETE FROM identity.two_factor_challenges" },
        { "student access delete", "DELETE FROM identity.student_class_access" },
        { "subject delete", "DELETE FROM academic.subjects" },
        { "chapter delete", "DELETE FROM academic.chapters" },
        { "item delete", "DELETE FROM content.items" },
        { "version delete", "DELETE FROM content.versions" },
        { "decision delete", "DELETE FROM content.version_decisions" },
        { "question detail delete", "DELETE FROM content.question_details" },
        { "quiz delete", "DELETE FROM assessment.quizzes" },
        { "attempt delete", "DELETE FROM assessment.quiz_attempts" },
        { "attempt question delete", "DELETE FROM assessment.attempt_questions" },
        { "test delete", "DELETE FROM assessment.tests" },
        { "reservation delete", "DELETE FROM assessment.reserved_questions" },
        { "test attempt delete", "DELETE FROM assessment.test_attempts" },
        { "test answer delete", "DELETE FROM assessment.test_attempt_answers" },
        { "revision attempt delete", "DELETE FROM assessment.revision_attempts" },
        { "revision question delete", "DELETE FROM assessment.revision_attempt_questions" },
        // L9a: a bookmark never changes; a note changes only its text, version and time.
        { "bookmark update", "UPDATE student_tools.bookmarks SET created_at = created_at" },
        { "note owner update", "UPDATE student_tools.notes SET student_id = student_id" },
        { "note lesson update", "UPDATE student_tools.notes SET content_item_id = content_item_id, class_id = class_id" },
        { "truncate notes", "TRUNCATE student_tools.notes" },
        { "truncate bookmarks", "TRUNCATE student_tools.bookmarks" },
        { "outbox delete", "DELETE FROM notification.outbox_messages" },
        { "settings delete", "DELETE FROM platform.settings" },
        { "key ring delete", "DELETE FROM platform.data_protection_keys" },
        // TRUNCATE anywhere, including tables the API deletes from.
        { "truncate users", "TRUNCATE identity.users CASCADE" },
        { "truncate role permissions", "TRUNCATE identity.role_permissions" },
        { "truncate translations", "TRUNCATE content.text_note_translations" },
        { "truncate outbox", "TRUNCATE notification.outbox_messages" },
        { "truncate settings", "TRUNCATE platform.settings" },
        // The outbox: the Worker's columns and every payload stay unreadable.
        { "outbox payload read", "SELECT protected_payload FROM notification.outbox_messages" },
        { "outbox id read", "SELECT id FROM notification.outbox_messages" },
        { "outbox schedule read", "SELECT next_attempt_at FROM notification.outbox_messages" },
        { "outbox attempts read", "SELECT attempts FROM notification.outbox_messages" },
        { "outbox lease read", "SELECT lease_until, claim_id FROM notification.outbox_messages" },
        { "outbox expiry read", "SELECT expires_at FROM notification.outbox_messages" },
        { "outbox schedule write", "UPDATE notification.outbox_messages SET next_attempt_at = now(), attempts = 0" },
        { "outbox recipient write", "UPDATE notification.outbox_messages SET recipient_user_id = recipient_user_id" },
        // Hangfire and the migration history.
        { "hangfire read", "SELECT 1 FROM hangfire.job" },
        { "hangfire schema read", "SELECT 1 FROM hangfire.\"schema\"" },
        { "migration history read", "SELECT 1 FROM public.__ef_migrations_history" },
        { "migration history write", "INSERT INTO public.__ef_migrations_history (migration_id, product_version) VALUES ('x', 'y')" },
        // DDL and ownership.
        { "create table", "CREATE TABLE identity.m1_probe (id int)" },
        { "create table in public", "CREATE TABLE public.m1_probe (id int)" },
        { "alter table", "ALTER TABLE identity.users ADD COLUMN m1_probe int" },
        { "create index", "CREATE INDEX m1_probe ON identity.users (email)" },
        { "create function", "CREATE FUNCTION platform.m1_probe() RETURNS int LANGUAGE sql AS 'SELECT 1'" },
        { "create schema", "CREATE SCHEMA m1_probe" },
        { "drop trigger", "DROP TRIGGER trg_audit_logs_append_only ON audit.audit_logs" },
        { "grant", "GRANT SELECT ON identity.users TO lp_worker" },
    };

    [Theory]
    [MemberData(nameof(ForbiddenStatements))]
    public void Forbidden_IsRefusedWith42501(string name, string sql)
    {
        Assert.True(AsApi(sql) is "42501", $"lp_api was not refused: {name}");
    }

    [Fact]
    public void LpApi_CannotBecomeTheSchemaOwnerOrAnotherRole_OnItsOwnConnection()
    {
        foreach (var role in new[] { "lp_schema_owner", "lp_migrator", "lp_worker", factory.Superuser })
        {
            Assert.Equal($"{role} 42501", $"{role} {AsApiConnection($"SET ROLE {role}")}");
        }

        // Known limit (D7, not changed by M1): PUBLIC's database default TEMPORARY lets lp_api create temporary tables.
        Assert.Null(AsApiConnection("CREATE TEMP TABLE m1_temp_probe (id int)"));
    }

    // ------------------------------------------------------------------ DELETE: each of the twenty-four grants is necessary

    public static TheoryData<string, string> DeleteStatements => new()
    {
        // table, the code's statement shape (keys from the session or the entity; no rows match here)
        { "academic.subject_translations", $"DELETE FROM academic.subject_translations WHERE subject_id = '{Guid.NewGuid()}' AND language_code = 'bn' AND xmin = '1'::xid" },
        { "academic.chapter_translations", $"DELETE FROM academic.chapter_translations WHERE chapter_id = '{Guid.NewGuid()}' AND language_code = 'bn' AND xmin = '1'::xid" },
        { "academic.topic_translations", $"DELETE FROM academic.topic_translations WHERE topic_id = '{Guid.NewGuid()}' AND language_code = 'bn' AND xmin = '1'::xid" },
        { "academic.subtopic_translations", $"DELETE FROM academic.subtopic_translations WHERE subtopic_id = '{Guid.NewGuid()}' AND language_code = 'bn' AND xmin = '1'::xid" },
        { "academic.subject_groups", $"DELETE FROM academic.subject_groups WHERE subject_id = '{Guid.NewGuid()}' AND group_code = 'Science'" },
        { "content.text_note_translations", $"DELETE FROM content.text_note_translations WHERE version_id = '{Guid.NewGuid()}' AND NOT (language_code = ANY (ARRAY['bn']))" },
        { "content.version_assets", $"DELETE FROM content.version_assets WHERE id = '{Guid.NewGuid()}'" },
        { "content.question_options", $"DELETE FROM content.question_options WHERE version_id = '{Guid.NewGuid()}'" },
        { "content.question_option_translations", $"DELETE FROM content.question_option_translations WHERE version_id = '{Guid.NewGuid()}'" },
        { "content.question_explanations", $"DELETE FROM content.question_explanations WHERE version_id = '{Guid.NewGuid()}'" },
        { "content.cq_part_answers", $"DELETE FROM content.cq_part_answers WHERE version_id = '{Guid.NewGuid()}'" },
        { "content.cq_part_prompts", $"DELETE FROM content.cq_part_prompts WHERE version_id = '{Guid.NewGuid()}'" },
        { "content.cq_parts", $"DELETE FROM content.cq_parts WHERE version_id = '{Guid.NewGuid()}'" },
        { "content.version_videos", $"DELETE FROM content.version_videos WHERE version_id = '{Guid.NewGuid()}'" },
        { "assessment.quiz_translations", $"DELETE FROM assessment.quiz_translations WHERE quiz_id = '{Guid.NewGuid()}'" },
        { "assessment.quiz_rules", $"DELETE FROM assessment.quiz_rules WHERE quiz_id = '{Guid.NewGuid()}'" },
        { "assessment.test_translations", $"DELETE FROM assessment.test_translations WHERE test_id = '{Guid.NewGuid()}'" },
        { "assessment.test_questions", $"DELETE FROM assessment.test_questions WHERE test_id = '{Guid.NewGuid()}'" },
        { "identity.user_class_access", $"DELETE FROM identity.user_class_access WHERE user_id = '{Guid.NewGuid()}' AND class_id = '{Class6}'" },
        { "identity.role_permissions", $"DELETE FROM identity.role_permissions WHERE role_id = '{Guid.NewGuid()}' AND permission_id = '{Guid.NewGuid()}'" },
        { "identity.recovery_codes", $"DELETE FROM identity.recovery_codes WHERE user_id = '{Guid.NewGuid()}'" },
        { "identity.user_tokens", $"DELETE FROM identity.user_tokens WHERE user_id = '{Guid.NewGuid()}' AND login_provider = '[AspNetUserStore]' AND name = 'AuthenticatorKey'" },
        { "student_tools.bookmarks", $"DELETE FROM student_tools.bookmarks WHERE student_id = '{Guid.NewGuid()}' AND content_item_id = '{Guid.NewGuid()}'" },
        { "student_tools.notes", $"DELETE FROM student_tools.notes WHERE student_id = '{Guid.NewGuid()}' AND content_item_id = '{Guid.NewGuid()}'" },
    };

    [Theory]
    [MemberData(nameof(DeleteStatements))]
    public void Delete_EachOfTheTwentyFourGrantsIsNecessary(string table, string sql)
    {
        Assert.Null(AsApi(sql));
        Assert.Equal("42501", AsApi(sql, revoke: $"REVOKE DELETE ON {table} FROM lp_api"));
    }

    // ------------------------------------------------------------------ triggers and functions run with lp_api's rights

    [Fact]
    public async Task ContentTriggers_RunAsLpApi_WithTheirReadsLocksAndPublicExecute()
    {
        var author = await TestAccounts.CreateAsync(factory);
        var subject = NewSubjectSql(out var subjectId);
        var itemId = Guid.NewGuid();
        var item = $"""
            INSERT INTO content.items (id, class_id, anchor_kind, subject_id, chapter_id, topic_id, subtopic_id, content_type, status, created_by, created_at)
            VALUES ('{itemId}', '{Class6}', 'Subject', '{subjectId}', NULL, NULL, NULL, 'TextNote', 'Active', '{author.Id}', now());
            """;
        var version = $"""
            INSERT INTO content.versions (id, item_id, number, state, author_id, source_version_id, created_at)
            VALUES ('{Guid.NewGuid()}', '{itemId}', 1, 'Draft', '{author.Id}', NULL, now());
            SET CONSTRAINTS ALL IMMEDIATE;
            """;

        // The whole path works with exactly the grants, the deferred consistency check included.
        Assert.Null(AsApi(item + version, setup: subject));

        // content.items_before_insert calls content.anchor_class_id, which reads the academic tables as lp_api ...
        Assert.Equal("42501", AsApi(item, setup: subject, revoke: "REVOKE SELECT (class_id) ON academic.subjects FROM lp_api"));
        // ... through PUBLIC's EXECUTE on the function (D7: an explicit grant would be needed if that is ever revoked).
        Assert.Equal("False", _db.Single("SELECT has_function_privilege('lp_api', 'content.anchor_class_id(text, uuid, uuid, uuid, uuid, uuid)', 'EXECUTE') AND NOT EXISTS (SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(coalesce(p.proacl, acldefault('f', p.proowner))) x WHERE p.oid = 'content.anchor_class_id(text, uuid, uuid, uuid, uuid, uuid)'::regprocedure AND x.grantee = 0)"));
        Assert.Equal("42501", AsApi(item, setup: subject,
            revoke: "REVOKE EXECUTE ON FUNCTION content.anchor_class_id(text, uuid, uuid, uuid, uuid, uuid) FROM PUBLIC"));
        // content.versions_before_insert locks the item FOR SHARE, which needs an UPDATE privilege on content.items ...
        Assert.Equal("42501", AsApi(item + version, setup: subject,
            revoke: "REVOKE UPDATE (status, archived_by, archived_at, published_version_id, is_preview, sort_order) ON content.items FROM lp_api"));
        // L2.1: content.items_before_insert reads the anchor's last position as lp_api (an insert never names it) ...
        Assert.Equal("42501", AsApi(item, setup: subject, revoke: "REVOKE SELECT (sort_order) ON content.items FROM lp_api"));
        // ... and content.versions_before_insert reads the item's content type as lp_api to require a lesson kind (without
        // the deferred whole-row check, which would refuse it too, and which never runs here: the transaction rolls back).
        var versionOnly = version.Replace("SET CONSTRAINTS ALL IMMEDIATE;", string.Empty, StringComparison.Ordinal);
        Assert.Null(AsApi(item + versionOnly, setup: subject));
        Assert.Equal("42501", AsApi(item + versionOnly, setup: subject, revoke: "REVOKE SELECT (content_type) ON content.items FROM lp_api"));
        // ... and the deferred content.check_item_consistency reads whole item rows (SELECT *).
        Assert.Equal("42501", AsApi(item + version, setup: subject, revoke: "REVOKE SELECT (published_state) ON content.items FROM lp_api"));

        // The triggers still enforce their rules for lp_api: an item's class is its anchor's class; nothing is deleted.
        Assert.Equal("23514", AsApi(item.Replace($"'{Class6}', 'Subject'", $"'{Class9}', 'Subject'", StringComparison.Ordinal), setup: subject));
        Assert.Equal("42501", AsApi($"DELETE FROM content.items WHERE id = '{itemId}'", setup: subject + item));
    }

    [Fact]
    public async Task StudentToolsTriggers_RunAsLpApi_WithTheirReadsAndLock()
    {
        var author = await TestAccounts.CreateAsync(factory);
        var student = await TestAccounts.CreateAsync(factory, SystemRoles.Student);
        var itemId = Guid.NewGuid();
        var bookmarkId = Guid.NewGuid();
        var noteId = Guid.NewGuid();
        var lesson = NewSubjectSql(out var subjectId) + $"""
            INSERT INTO content.items (id, class_id, anchor_kind, subject_id, chapter_id, topic_id, subtopic_id, content_type, status, created_by, created_at)
            VALUES ('{itemId}', '{Class6}', 'Subject', '{subjectId}', NULL, NULL, NULL, 'TextNote', 'Active', '{author.Id}', now());
            """;

        // The statements of BookmarkRepository and NoteRepository, verbatim apart from the literal values. The triggers take
        // the Student's advisory lock (PUBLIC's EXECUTE) and read the account's role and the lesson's class and type.
        var tools = $"""
            INSERT INTO student_tools.bookmarks (id, student_id, target_kind, content_item_id, quiz_id, test_id, class_id, created_at)
            VALUES ('{bookmarkId}', '{student.Id}', 'Lesson', '{itemId}', NULL, NULL, '{Class6}', now())
            ON CONFLICT DO NOTHING;
            INSERT INTO student_tools.notes (id, student_id, content_item_id, class_id, body, version, created_at, updated_at)
            VALUES ('{noteId}', '{student.Id}', '{itemId}', '{Class6}', 'note', 1, now(), now())
            ON CONFLICT (student_id, content_item_id) DO NOTHING;
            UPDATE student_tools.notes SET body = 'changed', version = version + 1, updated_at = now() + interval '1 second'
            WHERE student_id = '{student.Id}' AND content_item_id = '{itemId}' AND version = 1;
            DELETE FROM student_tools.notes WHERE id = '{noteId}' AND student_id = '{student.Id}';
            DELETE FROM student_tools.notes WHERE student_id = '{student.Id}' AND content_item_id = '{itemId}';
            DELETE FROM student_tools.bookmarks WHERE id = '{bookmarkId}' AND student_id = '{student.Id}';
            """;
        Assert.Null(AsApi(tools, setup: lesson));

        // Each trigger read is made with lp_api's own rights, so its column grant is necessary.
        Assert.Equal("42501", AsApi(tools, setup: lesson, revoke: "REVOKE SELECT (role_id) ON identity.users FROM lp_api"));
        Assert.Equal("42501", AsApi(tools, setup: lesson, revoke: "REVOKE SELECT (content_type) ON content.items FROM lp_api"));

        // The triggers still enforce their rules for lp_api: a bookmark's class is its target's class; a bookmark of a
        // non-Student account is refused; a bookmark never changes.
        Assert.Equal("23514", AsApi(tools.Replace($"'{Class6}', now())\nON CONFLICT DO NOTHING", $"'{Class9}', now())\nON CONFLICT DO NOTHING", StringComparison.Ordinal), setup: lesson));
        Assert.Equal("23514", AsApi(tools.Replace($"'{bookmarkId}', '{student.Id}'", $"'{bookmarkId}', '{author.Id}'", StringComparison.Ordinal), setup: lesson));
        Assert.Equal("42501", AsApi($"UPDATE student_tools.bookmarks SET created_at = now() WHERE id = '{bookmarkId}'", setup: lesson));
    }

    // ------------------------------------------------------------------ the outbox: queue and cancel only

    public static TheoryData<string, string?> OutboxRequirements => new()
    {
        { "-- none", null },
        { "REVOKE SELECT (recipient_user_id) ON notification.outbox_messages FROM lp_api", "42501" },
        { "REVOKE SELECT (kind) ON notification.outbox_messages FROM lp_api", "42501" },
        { "REVOKE SELECT (status) ON notification.outbox_messages FROM lp_api", "42501" },
        { "REVOKE SELECT (created_at) ON notification.outbox_messages FROM lp_api", "42501" },
        { "REVOKE UPDATE (protected_payload) ON notification.outbox_messages FROM lp_api", "42501" },
        { "REVOKE UPDATE (claim_id) ON notification.outbox_messages FROM lp_api", "42501" },
        { "REVOKE UPDATE (status_changed_at) ON notification.outbox_messages FROM lp_api", "42501" },
        { "REVOKE INSERT (claim_id) ON notification.outbox_messages FROM lp_api", "42501" },
        { "REVOKE INSERT (protected_payload) ON notification.outbox_messages FROM lp_api", "42501" },
    };

    [Theory]
    [MemberData(nameof(OutboxRequirements))]
    public async Task Outbox_QueueAndCancel_NeedExactlyTheirColumns(string revoke, string? expected)
    {
        var recipient = await TestAccounts.CreateAsync(factory);

        // OutboxMessageRepository.AddAsync and CancelActiveAsync, verbatim apart from the literal values.
        var queueAndCancel = $"""
            INSERT INTO notification.outbox_messages
                (id, kind, recipient_user_id, protected_payload, status, created_at, expires_at, status_changed_at,
                 next_attempt_at, attempts, lease_until, claim_id)
            VALUES ('{Guid.NewGuid()}', 'PasswordReset', '{recipient.Id}', 'protected', 'Pending', now(), now() + interval '1 hour', now(),
                    now(), 0, NULL, NULL);
            UPDATE notification.outbox_messages
            SET status = 'Cancelled', protected_payload = NULL, lease_until = NULL, claim_id = NULL,
                status_changed_at = GREATEST(now(), created_at)
            WHERE recipient_user_id = '{recipient.Id}' AND kind = 'PasswordReset' AND status IN ('Pending', 'Claimed');
            """;
        Assert.Equal(expected, AsApi(queueAndCancel, revoke: revoke.StartsWith("--", StringComparison.Ordinal) ? null : revoke));
    }

    // ------------------------------------------------------------------ the running host

    [Fact]
    public async Task TheApiHost_ConnectsAsLpApi_AndSignsInWithExactlyTheseGrants()
    {
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal("lp_api", await db.Database.SqlQuery<string>($"SELECT current_user::text AS \"Value\"").SingleAsync());
        }

        var account = await TestAccounts.CreateAsync(factory);
        using var client = factory.CreateBrowserClient();
        using var response = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        // The key ring was created by lp_api itself (no other identity wrote keys into this database).
        Assert.NotEqual("0", _db.Single("SELECT count(*) FROM platform.data_protection_keys"));
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.sessions WHERE user_id = '{account.Id}'"));
    }

    // ------------------------------------------------------------------ the script itself fails closed

    public static TheoryData<string, string, string?, string> UnsafeStartingStates => new()
    {
        // name, setup (superuser, in a copy of the template), cluster-wide cleanup, expected refusal text
        { "a table-level grant", "GRANT SELECT ON platform.settings TO lp_api", null, "platform.settings: lp_api has SELECT (table level)" },
        { "an extra column", "GRANT SELECT (description) ON identity.roles TO lp_api", null, "identity.roles.description: lp_api has SELECT" },
        { "UPDATE on roles (a row-lock grant)", "GRANT UPDATE (description) ON identity.roles TO lp_api", null, "identity.roles.description: lp_api has UPDATE" },
        { "UPDATE on classes (a row-lock grant)", "GRANT UPDATE (grade) ON academic.classes TO lp_api", null, "academic.classes.grade: lp_api has UPDATE" },
        { "a system column", "GRANT SELECT (ctid) ON identity.users TO lp_api", null, "identity.users.ctid: lp_api has SELECT" },
        { "a grant option", "GRANT SELECT (key) ON platform.settings TO lp_api WITH GRANT OPTION", null, "platform.settings.key: lp_api has SELECT WITH GRANT OPTION" },
        { "a student profile insert", "GRANT INSERT (user_id) ON identity.student_profiles TO lp_api", null, "identity.student_profiles.user_id: lp_api has INSERT" },
        { "TRUNCATE on the audit log", "GRANT TRUNCATE ON audit.audit_logs TO lp_api", null, "audit.audit_logs: lp_api has TRUNCATE (table level)" },
        { "an extra table-level DELETE", "GRANT DELETE ON identity.sessions TO lp_api", null, "identity.sessions: lp_api has DELETE (table level)" },
        { "a sequence privilege", "DO $$ BEGIN EXECUTE format('GRANT USAGE ON SEQUENCE %s TO lp_api', pg_get_serial_sequence('platform.data_protection_keys', 'id')); END $$", null, "lp_api has USAGE (table level)" },
        { "hangfire access", "GRANT USAGE ON SCHEMA hangfire TO lp_api", null, "schema hangfire: lp_api has USAGE" },
        { "migration history access", "GRANT SELECT ON public.__ef_migrations_history TO lp_api", null, "public.__ef_migrations_history: lp_api has SELECT (table level)" },
        { "create on a schema", "GRANT CREATE ON SCHEMA identity TO lp_api", null, "schema identity: lp_api has CREATE" },
        { "a PUBLIC table privilege", "GRANT SELECT ON identity.users TO PUBLIC", null, "identity.users: PUBLIC has SELECT (table level)" },
        { "a PUBLIC column privilege", "GRANT SELECT (email) ON identity.users TO PUBLIC", null, "identity.users.email: PUBLIC has SELECT" },
        { "PUBLIC create on schema public", "GRANT CREATE ON SCHEMA public TO PUBLIC", null, "schema public: PUBLIC has CREATE" },
        { "create on the database", "GRANT CREATE ON DATABASE {db} TO lp_api", null, "lp_api has CREATE" },
        { "a default privilege", "ALTER DEFAULT PRIVILEGES FOR ROLE lp_schema_owner IN SCHEMA identity GRANT SELECT ON TABLES TO lp_api", null, "default privileges of lp_schema_owner in identity" },
        { "a function privilege", "GRANT EXECUTE ON FUNCTION content.reject_change() TO lp_api", null, "lp_api has EXECUTE" },
        { "a security definer function", "CREATE FUNCTION platform.m1_probe() RETURNS int LANGUAGE sql SECURITY DEFINER AS 'SELECT 1'", null, "platform.m1_probe() is SECURITY DEFINER" },
        { "an unapproved definer function in content", "CREATE FUNCTION content.ob61_probe() RETURNS int LANGUAGE sql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS 'SELECT 1'", null, "content.ob61_probe() is SECURITY DEFINER and not approved" },
        { "PUBLIC EXECUTE on an approved definer function", "GRANT EXECUTE ON FUNCTION content.claim_asset_objects(integer) TO PUBLIC", null, "approved function content.claim_asset_objects(integer): PUBLIC has EXECUTE" },
        { "a weakened search_path", "ALTER FUNCTION content.reserve_asset_object(text, interval) SET search_path = content, pg_temp", null, "approved function content.reserve_asset_object(text,interval) is not SECURITY DEFINER, not owned by lp_schema_owner or not hardened" },
        { "an approved function made invoker", "ALTER FUNCTION content.complete_asset_object_purge(text, uuid) SECURITY INVOKER", null, "approved function content.complete_asset_object_purge(text,uuid) is not SECURITY DEFINER" },
        { "an approved function of another owner", "ALTER FUNCTION content.quarantine_asset_object(text) OWNER TO lp_migrator", null, "approved function content.quarantine_asset_object(text) is not SECURITY DEFINER, not owned by lp_schema_owner" },
        { "an approved function missing", "DROP TRIGGER trg_version_assets_track_object_delete ON content.version_assets; DROP FUNCTION content.version_assets_release_object()", null, "approved function content.version_assets_release_object() is missing" },
        { "the tracking table", "GRANT SELECT ON content.asset_objects TO lp_api", null, "content.asset_objects: lp_api has SELECT (table level)" },
        { "a Worker cleanup function for lp_api", "GRANT EXECUTE ON FUNCTION content.claim_asset_objects(integer) TO lp_api", null, "function content.claim_asset_objects(integer): lp_api has EXECUTE" },
        { "a Worker video status function for lp_api", "GRANT EXECUTE ON FUNCTION content.claim_video_status_checks(integer) TO lp_api", null, "function content.claim_video_status_checks(integer): lp_api has EXECUTE" },
        { "a grantable EXECUTE", "GRANT EXECUTE ON FUNCTION content.reserve_asset_object(text, interval) TO lp_api WITH GRANT OPTION", null, "function content.reserve_asset_object(text,interval): lp_api has EXECUTE WITH GRANT OPTION" },
        { "PUBLIC EXECUTE revoked (D7)", "REVOKE EXECUTE ON FUNCTION content.anchor_class_id(text, uuid, uuid, uuid, uuid, uuid) FROM PUBLIC", null, "lp_api cannot EXECUTE content.anchor_class_id" },
        { "an object owned by lp_api", "CREATE TABLE platform.m1_owned (id int); ALTER TABLE platform.m1_owned OWNER TO lp_api", null, "lp_api owns relation platform.m1_owned" },
        { "a table of another owner", "ALTER TABLE platform.settings OWNER TO lp_migrator", null, "table platform.settings is owned by lp_migrator, not lp_schema_owner" },
        { "a schema of another owner", "ALTER SCHEMA audit OWNER TO lp_migrator", null, "schema audit is owned by lp_migrator, not lp_schema_owner" },
        { "a missing column", "ALTER TABLE platform.settings RENAME COLUMN value TO value_old", null, "column platform.settings.value is missing" },
        { "a predefined role membership", "GRANT pg_read_all_data TO lp_api", "REVOKE pg_read_all_data FROM lp_api", "membership: lp_api is a member of pg_read_all_data" },
        { "a privileged attribute", "ALTER ROLE lp_api CREATEDB", "ALTER ROLE lp_api NOCREATEDB", "role lp_api has a privileged attribute" },
    };

    [Theory]
    [MemberData(nameof(UnsafeStartingStates))]
    public async Task TheProposedScript_RefusesAnUnsafeStartingState_AndChangesNothing(string name, string setup, string? cleanup, string refusal)
    {
        var database = CopyOfTemplate();
        var copy = new TestDatabase(HangfireScripts.ForDatabase(factory.PostgresConnectionString, database));
        try
        {
            copy.Execute(setup.Replace("{db}", database, StringComparison.Ordinal));
            var columnsBefore = copy.Column(LpApiColumnPrivileges);
            var othersBefore = copy.Column(LpApiOtherPrivileges);

            var run = await HangfireScripts.RunAsync(factory.PostgresContainer, database, factory.Superuser, HangfireScripts.ProposedApiGrants);

            Assert.True(run.ExitCode != 0, $"{name}: the script did not refuse");
            Assert.Contains("nothing was changed", run.Stderr, StringComparison.Ordinal);
            Assert.Contains(refusal, run.Stderr, StringComparison.Ordinal);
            Assert.Equal(columnsBefore, copy.Column(LpApiColumnPrivileges));
            Assert.Equal(othersBefore, copy.Column(LpApiOtherPrivileges));
        }
        finally
        {
            if (cleanup is not null)
            {
                _db.Execute(cleanup);
            }

            DropDatabase(database);
        }
    }

    [Fact]
    public async Task TheProposedScript_RefusesANonSuperuser()
    {
        var database = CopyOfTemplate();
        try
        {
            var run = await HangfireScripts.RunAsync(factory.PostgresContainer, database, "lp_migrator", HangfireScripts.ProposedApiGrants);

            Assert.True(run.ExitCode != 0);
            Assert.Contains("run this script as a superuser", run.Stderr, StringComparison.Ordinal);
            var copy = new TestDatabase(HangfireScripts.ForDatabase(factory.PostgresConnectionString, database));
            Assert.Empty(copy.Column(LpApiColumnPrivileges));
            Assert.Empty(copy.Column(LpApiOtherPrivileges));
        }
        finally
        {
            DropDatabase(database);
        }
    }

    [Fact]
    public async Task TheProposedScript_OnTheModelState_GrantsExactlyTheInventory_ASecondRunChangesNothing_AndTheWorkerScriptCoexists()
    {
        foreach (var workerFirst in new[] { false, true })
        {
            var database = CopyOfTemplate();
            var copy = new TestDatabase(HangfireScripts.ForDatabase(factory.PostgresConnectionString, database));
            try
            {
                Assert.Empty(copy.Column(LpApiColumnPrivileges));
                if (workerFirst)
                {
                    await HangfireScripts.ApplyProposedWorkerGrantsAsync(factory.PostgresContainer, database, factory.Superuser);
                }

                var first = await HangfireScripts.RunAsync(factory.PostgresContainer, database, factory.Superuser, HangfireScripts.ProposedApiGrants);
                Assert.True(first.ExitCode == 0, first.Stderr);
                var afterFirst = (copy.Column(LpApiColumnPrivileges), copy.Column(LpApiOtherPrivileges));
                var second = await HangfireScripts.RunAsync(factory.PostgresContainer, database, factory.Superuser, HangfireScripts.ProposedApiGrants);
                Assert.True(second.ExitCode == 0, second.Stderr);

                Assert.Equal(afterFirst.Item1.Order(StringComparer.Ordinal), copy.Column(LpApiColumnPrivileges).Order(StringComparer.Ordinal));
                Assert.Equal(afterFirst.Item2, copy.Column(LpApiOtherPrivileges));
                Assert.Equal(ExpectedColumnPrivileges.Order(StringComparer.Ordinal), afterFirst.Item1.Order(StringComparer.Ordinal));
                if (!workerFirst)
                {
                    // The Worker's script still accepts a database that has the API grants.
                    await HangfireScripts.ApplyProposedWorkerGrantsAsync(factory.PostgresContainer, database, factory.Superuser);
                }

                Assert.NotEmpty(copy.Column("SELECT 1 FROM pg_attribute a CROSS JOIN LATERAL aclexplode(a.attacl) x WHERE x.grantee = 'lp_worker'::regrole"));
            }
            finally
            {
                DropDatabase(database);
            }
        }
    }

    [Fact]
    public async Task TheProposedScript_IgnoresAHostileSessionSearchPath()
    {
        const string pinned = "SET LOCAL search_path = pg_catalog;";
        const string hijacked = "hostile search_path reached";
        var script = await File.ReadAllTextAsync(HangfireScripts.ProposedApiGrants);
        Assert.True(
            script.IndexOf(pinned, StringComparison.Ordinal) > script.IndexOf("BEGIN;", StringComparison.Ordinal)
            && script.IndexOf(pinned, StringComparison.Ordinal) < script.IndexOf("DO $environment$", StringComparison.Ordinal),
            "the script pins search_path right after BEGIN, before its first statement");

        var database = CopyOfTemplate();
        var copy = new TestDatabase(new NpgsqlConnectionStringBuilder(HangfireScripts.ForDatabase(factory.PostgresConnectionString, database)) { Pooling = false }.ConnectionString);
        var unpinned = Path.Combine(Path.GetTempPath(), $"m1-unpinned-{Guid.NewGuid():N}.sql");
        try
        {
            copy.Execute($"""
                CREATE SCHEMA hostile;
                CREATE FUNCTION hostile.current_setting(text) RETURNS text LANGUAGE plpgsql
                    AS $f$ BEGIN RAISE EXCEPTION '{hijacked}: current_setting'; END $f$;
                CREATE FUNCTION hostile.current_database() RETURNS name LANGUAGE plpgsql
                    AS $f$ BEGIN RAISE EXCEPTION '{hijacked}: current_database'; END $f$;
                ALTER DATABASE {database} SET search_path = hostile, pg_catalog, public;
                """);

            await File.WriteAllTextAsync(unpinned, script.Replace(pinned, "-- (removed for the test)", StringComparison.Ordinal));
            var unprotected = await HangfireScripts.RunAsync(factory.PostgresContainer, database, factory.Superuser, unpinned);
            Assert.True(unprotected.ExitCode != 0, "the unpinned copy was not redirected");
            Assert.Contains(hijacked, unprotected.Stderr, StringComparison.Ordinal);

            var run = await HangfireScripts.RunAsync(factory.PostgresContainer, database, factory.Superuser, HangfireScripts.ProposedApiGrants);
            Assert.True(run.ExitCode == 0, run.Stderr);

            copy.Execute($"ALTER DATABASE {database} RESET search_path");
            Assert.Equal(ExpectedColumnPrivileges.Order(StringComparer.Ordinal), copy.Column(LpApiColumnPrivileges).Order(StringComparer.Ordinal));
            Assert.Equal("false", copy.Single("SELECT has_schema_privilege('lp_api', 'hostile', 'USAGE')::text"));
        }
        finally
        {
            File.Delete(unpinned);
            DropDatabase(database);
        }
    }

    // ------------------------------------------------------------------ helpers

    private IEnumerable<string> GrantedTables() => ExpectedGroups.Select(group => group.Table).Distinct();

    private static string NewSubjectSql(out Guid subjectId)
    {
        subjectId = Guid.NewGuid();
        var code = "M" + new string(Guid.NewGuid().ToString("N").Where(char.IsLetter).Take(5).Select(char.ToUpperInvariant).ToArray()).PadRight(5, 'Q');
        return $"""
            INSERT INTO academic.subjects (id, edition_id, class_id, code, display_order, created_at)
            VALUES ('{subjectId}', '{Edition}', '{Class6}', '{code}', 90, now());
            """;
    }

    private static string NewDraftVersionSql(Guid author, out Guid versionId)
    {
        var subject = NewSubjectSql(out var subjectId);
        var itemId = Guid.NewGuid();
        versionId = Guid.NewGuid();
        return subject + $"""
            INSERT INTO content.items (id, class_id, anchor_kind, subject_id, content_type, status, created_by, created_at)
            VALUES ('{itemId}', '{Class6}', 'Subject', '{subjectId}', 'TextNote', 'Active', '{author}', now());
            INSERT INTO content.versions (id, item_id, number, state, author_id, created_at)
            VALUES ('{versionId}', '{itemId}', 1, 'Draft', '{author}', now());
            """;
    }

    /// <summary>A role and a permission it may hold (the per-role delegation policy, OB-59).</summary>
    private (string Role, string Permission) EligiblePair()
    {
        var row = _db.Rows("SELECT role_id::text, permission_id::text FROM identity.permission_role_eligibility ORDER BY 1, 2 LIMIT 1").Single();
        return (row[0], row[1]);
    }

    /// <summary>
    /// Runs <paramref name="sql"/> as lp_api in a transaction that is always rolled back: as the superuser it first runs
    /// <paramref name="setup"/> (seed rows) and <paramref name="revoke"/>, then <c>SET LOCAL ROLE lp_api</c>. The SQLSTATE,
    /// or null.
    /// </summary>
    private string? AsApi(string sql, string? setup = null, string? revoke = null)
    {
        using var connection = new NpgsqlConnection(factory.SuperuserProbeConnectionString);
        connection.Open();
        using var transaction = connection.BeginTransaction();
        try
        {
            if (setup is not null)
            {
                Run(setup);
            }

            if (revoke is not null)
            {
                Run(revoke);
            }

            Run("SET LOCAL ROLE lp_api");
            Run(sql);
            return null;
        }
        catch (PostgresException exception)
        {
            return exception.SqlState;
        }
        finally
        {
            transaction.Rollback();
        }

        void Run(string statement)
        {
            using var command = new NpgsqlCommand(statement, connection, transaction);
            command.ExecuteNonQuery();
        }
    }

    /// <summary>Runs <paramref name="sql"/> on lp_api's own connection, in a transaction that is rolled back.</summary>
    private string? AsApiConnection(string sql)
    {
        using var connection = new NpgsqlConnection(factory.ApiProbeConnectionString);
        connection.Open();
        using var transaction = connection.BeginTransaction();
        try
        {
            using var command = new NpgsqlCommand(sql, connection, transaction);
            command.ExecuteNonQuery();
            return null;
        }
        catch (PostgresException exception)
        {
            return exception.SqlState;
        }
        finally
        {
            transaction.Rollback();
        }
    }

    private string CopyOfTemplate()
    {
        var name = "m1_" + Guid.NewGuid().ToString("N")[..12];
        _db.Execute($"CREATE DATABASE {name} TEMPLATE {LeastPrivilegeApiFactory.Template}");
        return name;
    }

    private void DropDatabase(string name) => _db.Execute($"DROP DATABASE IF EXISTS {name} WITH (FORCE)");
}
