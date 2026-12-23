using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Persistence;

/// <summary>Own container: these tests roll the schema back and forth.</summary>
public sealed class MigrationSafetyApiFactory : ContainersApiFactory;

/// <summary>
/// Migration safety for the S1, L1, S4, C0 and G1 (notification outbox) migrations (approved S1.1 safeguard), only against disposable
/// containers: rolling back removes exactly the S1.1 objects and never touches the F4 localization
/// tables, their data or their history row; the migration can be re-applied; and the idempotent
/// deployment script can run twice.
/// </summary>
public sealed class MigrationSafetyTests(MigrationSafetyApiFactory factory) : IClassFixture<MigrationSafetyApiFactory>
{
    private const string F4Migration = "20261104040248_Platform_AddLanguagesAndSettings";
    private const string IdentityInitialMigration = "20261105013537_Identity_Initial";
    private const string SessionStampMigration = "20261105062942_Identity_SessionSecurityStamp";
    private const string RolePermissionsMigration = "20261111173147_Identity_RolePermissions";
    private const string TwoFactorMigration = "20261112115626_Identity_TwoFactor";
    private const string AcademicInitialMigration = "20261113091934_Academic_Initial";
    private const string PermissionEligibilityMigration = "20261119050312_Identity_PermissionRoleEligibility";
    private const string StudentDeclaredClassMigration = "20261119111027_Identity_StudentDeclaredClass";
    private const string ClassAccessMigration = "20261119114059_Identity_ClassAccess";
    private const string ContentInitialMigration = "20261128151522_Content_Initial";
    private const string NotificationInitialMigration = "20261201013733_Notification_Initial";
    private const string NotificationDispatchMigration = "20261203104514_Notification_Dispatch";
    private const string HasPasswordMigration = "20261204150903_Identity_HasPassword";
    private const string ContentAssetsMigration = "20261205174603_Content_Assets";
    private const string ContentAssetObjectsMigration = "20261209192503_Content_AssetObjects";
    private const string ContentPreviewMigration = "20261214065352_Content_Preview";
    private const string QuestionBankMigration = "20261214093204_Assessment_QuestionBank";
    private const string TestsMigration = "20261214193351_Assessment_Tests";
    private const string CqQuestionsMigration = "20261215035605_Content_CqQuestions";
    private const string CqGradingMigration = "20261215063011_Assessment_CqGrading";
    private const string LessonStructureMigration = "20261217172958_Content_LessonStructure";
    private const string VideosMigration = "20261218124144_Content_Videos";
    private const string VideoStatusSyncMigration = "20261219104252_Content_VideoStatusSync";
    private const string RevisionMigration = "20261220130718_Assessment_Revision";
    private const string StudentToolsMigration = "20261222004144_StudentTools_BookmarksNotes";

    private const string HasPasswordIsGenerated =
        "SELECT 1 FROM pg_attribute WHERE attrelid = 'identity.users'::regclass AND attname = 'has_password' AND attgenerated = 's' AND attnotnull";

    [Fact]
    public async Task RollbackToF4_RemovesOnlyS1Objects_KeepsF4Data_AndCanBeReapplied()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var migrator = db.GetService<IMigrator>();

        // F4 data that must survive the rollback untouched.
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE platform.settings SET value = '\"en\"' WHERE key = 'localization.default_language'");
        var s1Migrations = (await db.Database.GetAppliedMigrationsAsync()).Skip(1).ToList();
        Assert.Equal([IdentityInitialMigration, SessionStampMigration, RolePermissionsMigration, TwoFactorMigration, AcademicInitialMigration, PermissionEligibilityMigration, StudentDeclaredClassMigration, ClassAccessMigration, ContentInitialMigration, NotificationInitialMigration, NotificationDispatchMigration, HasPasswordMigration, ContentAssetsMigration, ContentAssetObjectsMigration, ContentPreviewMigration, QuestionBankMigration, TestsMigration, CqQuestionsMigration, CqGradingMigration, LessonStructureMigration, VideosMigration, VideoStatusSyncMigration, RevisionMigration, StudentToolsMigration], s1Migrations);

        await migrator.MigrateAsync(F4Migration);

        Assert.False(await ExistsAsync("SELECT 1 FROM pg_namespace WHERE nspname = 'identity'"));
        Assert.False(await ExistsAsync("SELECT 1 FROM pg_namespace WHERE nspname = 'audit'"));
        Assert.False(await ExistsAsync("SELECT 1 FROM pg_namespace WHERE nspname = 'academic'"));
        Assert.False(await ExistsAsync("SELECT 1 FROM pg_namespace WHERE nspname = 'content'"));
        Assert.False(await ExistsAsync("SELECT 1 FROM pg_namespace WHERE nspname = 'notification'"));
        Assert.False(await ExistsAsync("SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace WHERE n.nspname = 'content'"));
        Assert.False(await ExistsAsync("SELECT 1 WHERE to_regclass('platform.data_protection_keys') IS NOT NULL"));
        Assert.False(await ExistsAsync("SELECT 1 FROM pg_proc WHERE proname = 'reject_audit_log_change'"));
        Assert.Equal(["bn", "en"], await ListAsync("SELECT code FROM platform.languages ORDER BY sort_order"));
        Assert.Equal(["\"en\""], await ListAsync("SELECT value::text FROM platform.settings WHERE key = 'localization.default_language'"));
        Assert.Equal([F4Migration], await ListAsync("SELECT migration_id FROM public.__ef_migrations_history ORDER BY migration_id"));

        await migrator.MigrateAsync();

        Assert.Equal([F4Migration, .. s1Migrations], await ListAsync("SELECT migration_id FROM public.__ef_migrations_history ORDER BY migration_id"));
        Assert.True(await ExistsAsync("SELECT 1 FROM pg_constraint WHERE conname = 'ck_sessions_security_stamp_hash_length'"));
        Assert.True(await ExistsAsync("SELECT 1 FROM pg_constraint WHERE conname = 'ck_two_factor_challenges_lifetime'"));
        Assert.Equal(["4"], await ListAsync("SELECT count(*)::text FROM identity.roles"));
        Assert.Equal(["8"], await ListAsync("SELECT count(*)::text FROM academic.classes"));
        Assert.True(await ExistsAsync("SELECT 1 FROM pg_constraint WHERE conname = 'fk_items_published_version' AND condeferrable AND condeferred"));
        Assert.Equal(["4"], await ListAsync("SELECT count(*)::text FROM identity.permissions WHERE \"group\" = 'content'"));
        Assert.True(await ExistsAsync("SELECT 1 WHERE to_regclass('notification.outbox_messages') IS NOT NULL"));
        Assert.True(await ExistsAsync("SELECT 1 WHERE to_regclass('notification.ux_outbox_messages_active_per_recipient_kind') IS NOT NULL"));
        Assert.True(await ExistsAsync(HasPasswordIsGenerated));
        Assert.Equal(["\"en\""], await ListAsync("SELECT value::text FROM platform.settings WHERE key = 'localization.default_language'"));
    }

    [Fact]
    public async Task IdempotentScript_RunTwiceOnAnEmptyDatabase_CreatesTheSchemaOnce()
    {
        string script;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            script = scope.ServiceProvider.GetRequiredService<AppDbContext>()
                .GetService<IMigrator>()
                .GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
        }

        var database = $"idempotent_{Guid.NewGuid():N}";
        await ExecuteAsync(factory.PostgresConnectionString, $"CREATE DATABASE {database}");
        var target = new NpgsqlConnectionStringBuilder(factory.PostgresConnectionString) { Database = database }.ConnectionString;

        await ExecuteAsync(target, script);
        await ExecuteAsync(target, script);

        Assert.Equal(["25"], await ListAsync("SELECT count(*)::text FROM public.__ef_migrations_history", target));
        Assert.True(await ExistsAsync(HasPasswordIsGenerated, target));
        Assert.True(await ExistsAsync(
            "SELECT 1 FROM information_schema.columns WHERE table_schema = 'notification' AND table_name = 'outbox_messages' AND column_name = 'claim_id' AND is_nullable = 'YES'",
            target));
        Assert.Equal(["ux_outbox_messages_active_per_recipient_kind"], await ListAsync(
            "SELECT indexname::text FROM pg_indexes WHERE schemaname = 'notification' AND indexname LIKE 'ux_%'", target));
        Assert.Equal(["1"], await ListAsync("SELECT count(*)::text FROM information_schema.tables WHERE table_schema = 'notification'", target));
        Assert.True(await ExistsAsync(
            "SELECT 1 FROM information_schema.columns WHERE table_schema = 'identity' AND table_name = 'student_profiles' AND column_name = 'declared_class_id' AND is_nullable = 'YES'",
            target));
        Assert.Equal(["18"], await ListAsync("SELECT count(*)::text FROM identity.permissions", target));
        Assert.Equal(["0|0"], await ListAsync(
            "SELECT (SELECT count(*) FROM identity.user_class_access) || '|' || (SELECT count(*) FROM identity.student_class_access)", target));
        Assert.True(await ExistsAsync(
            "SELECT 1 FROM pg_constraint WHERE conname = 'fk_student_profiles_student_class_access_primary_class' AND condeferrable AND condeferred",
            target));
        Assert.Equal(["12"], await ListAsync("SELECT count(*)::text FROM identity.permission_role_eligibility", target));
        Assert.Equal(["16"], await ListAsync("SELECT count(*)::text FROM information_schema.tables WHERE table_schema = 'content'", target)); // L3.1: + videos, version_videos; L3.2a B2: + video_status_checks
        Assert.Equal(["16"], await ListAsync("SELECT count(*)::text FROM information_schema.tables WHERE table_schema = 'assessment'", target));
        Assert.Equal(["2"], await ListAsync("SELECT count(*)::text FROM information_schema.tables WHERE table_schema = 'student_tools'", target)); // L9a: bookmarks, notes
        Assert.True(await ExistsAsync("SELECT 1 FROM pg_trigger WHERE tgname = 'trg_versions_consistency' AND tgdeferrable AND tginitdeferred", target));
        Assert.Equal(["11"], await ListAsync("SELECT count(*)::text FROM information_schema.tables WHERE table_schema = 'academic'", target));
        Assert.Equal(["8|1"], await ListAsync("SELECT (SELECT count(*) FROM academic.classes) || '|' || (SELECT count(*) FROM academic.curriculum_editions)", target));
        Assert.Equal(["0"], await ListAsync("SELECT count(*)::text FROM identity.role_permissions", target));
        Assert.True(await ExistsAsync(
            "SELECT 1 FROM information_schema.columns WHERE table_schema = 'identity' AND table_name = 'sessions' AND column_name = 'security_stamp_hash' AND is_nullable = 'NO'",
            target));
        Assert.Equal(["4"], await ListAsync("SELECT count(*)::text FROM identity.roles", target));
        Assert.Equal(["2"], await ListAsync("SELECT count(*)::text FROM platform.languages", target));
        Assert.True(await ExistsAsync("SELECT 1 FROM pg_trigger WHERE tgname = 'trg_audit_logs_append_only'", target));
        Assert.True(await ExistsAsync("SELECT 1 WHERE to_regclass('identity.two_factor_challenges') IS NOT NULL AND to_regclass('identity.recovery_codes') IS NOT NULL", target));
    }

    [Fact]
    public async Task ContentPreview_RollsBackToTheEarlierTrigger_WithoutThePermission_AndCanBeReapplied()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var migrator = scope.ServiceProvider.GetRequiredService<AppDbContext>().GetService<IMigrator>();
        const string column =
            "SELECT 1 FROM information_schema.columns WHERE table_schema = 'content' AND table_name = 'items' AND column_name = 'is_preview' AND is_nullable = 'NO' AND column_default = 'false'";
        const string trigger =
            "SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace WHERE n.nspname = 'content' AND p.proname = 'items_before_update' AND p.prosrc LIKE '%is_preview%'";
        const string permission = "SELECT 1 FROM identity.permissions WHERE code = 'content.preview'";
        const string eligibility =
            "SELECT 1 FROM identity.permission_role_eligibility e JOIN identity.permissions p ON p.id = e.permission_id WHERE p.code = 'content.preview'";

        await migrator.MigrateAsync(ContentAssetObjectsMigration);

        Assert.False(await ExistsAsync(column.Replace(" AND is_nullable = 'NO' AND column_default = 'false'", "")));
        Assert.False(await ExistsAsync(trigger));
        Assert.True(await ExistsAsync(
            "SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace WHERE n.nspname = 'content' AND p.proname = 'items_before_update'"));
        Assert.False(await ExistsAsync(permission));
        Assert.False(await ExistsAsync(eligibility));

        await migrator.MigrateAsync();

        Assert.True(await ExistsAsync(column));
        Assert.True(await ExistsAsync(trigger));
        Assert.True(await ExistsAsync(permission));
        Assert.True(await ExistsAsync(eligibility));
    }

    [Fact]
    public async Task QuestionBank_RollsBackWithoutItsTablesTriggersOrPermission_AndCanBeReapplied()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var migrator = scope.ServiceProvider.GetRequiredService<AppDbContext>().GetService<IMigrator>();
        const string schema = "SELECT 1 FROM pg_namespace WHERE nspname = 'assessment'";
        const string questionTables =
            "SELECT 1 WHERE to_regclass('content.question_options') IS NOT NULL AND to_regclass('content.question_details') IS NOT NULL";
        const string submitTrigger = "SELECT 1 FROM pg_trigger WHERE tgname = 'trg_versions_question_complete'";
        const string permission = "SELECT 1 FROM identity.permissions WHERE code = 'quiz.manage' AND \"group\" = 'quiz'";
        const string contentType = "SELECT 1 FROM pg_constraint WHERE conname = 'ck_items_content_type' AND pg_get_constraintdef(oid) LIKE '%McqQuestion%'";

        // A granted quiz.manage must not block the rollback: Down removes the grant before the eligibility and permission
        // rows (role_permissions references them with RESTRICT).
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlRawAsync(
            "INSERT INTO identity.role_permissions (role_id, permission_id) VALUES ('00000000-0000-7000-8000-000000000002', '00000000-0000-7000-8000-000000000116') ON CONFLICT DO NOTHING");

        await migrator.MigrateAsync(ContentPreviewMigration);

        Assert.False(await ExistsAsync("SELECT 1 FROM identity.role_permissions WHERE permission_id = '00000000-0000-7000-8000-000000000116'"));
        Assert.False(await ExistsAsync(schema));
        Assert.False(await ExistsAsync(questionTables));
        Assert.False(await ExistsAsync(submitTrigger));
        Assert.False(await ExistsAsync(permission));
        Assert.False(await ExistsAsync(contentType));
        Assert.False(await ExistsAsync("SELECT 1 FROM pg_proc WHERE proname IN ('question_rows_require_draft', 'versions_question_complete')"));

        await migrator.MigrateAsync();

        Assert.True(await ExistsAsync(schema));
        Assert.True(await ExistsAsync(questionTables));
        Assert.True(await ExistsAsync(submitTrigger));
        Assert.True(await ExistsAsync(permission));
        Assert.True(await ExistsAsync(contentType));
    }

    [Fact]
    public async Task Tests_RollBackWithoutTheirTablesTriggersOrPermissions_RestoreThePracticeTrigger_AndCanBeReapplied()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var migrator = scope.ServiceProvider.GetRequiredService<AppDbContext>().GetService<IMigrator>();
        const string tables =
            "SELECT 1 WHERE to_regclass('assessment.tests') IS NOT NULL AND to_regclass('assessment.test_attempts') IS NOT NULL " +
            "AND to_regclass('assessment.reserved_questions') IS NOT NULL AND to_regclass('assessment.test_attempt_answers') IS NOT NULL";
        const string permissions = "SELECT 1 FROM identity.permissions WHERE code IN ('exam.manage', 'exam.grade') AND \"group\" = 'exam' HAVING count(*) = 2";
        const string practiceRefusesReserved =
            "SELECT 1 FROM pg_proc WHERE proname = 'attempt_questions_before_insert' AND prosrc LIKE '%reserved_questions%'";

        // Granted exam permissions must not block the rollback (Down removes the grants first).
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlRawAsync(
            "INSERT INTO identity.role_permissions (role_id, permission_id) VALUES " +
            "('00000000-0000-7000-8000-000000000002', '00000000-0000-7000-8000-000000000117'), " +
            "('00000000-0000-7000-8000-000000000002', '00000000-0000-7000-8000-000000000118') ON CONFLICT DO NOTHING");

        await migrator.MigrateAsync(QuestionBankMigration);

        Assert.False(await ExistsAsync("SELECT 1 FROM identity.role_permissions WHERE permission_id IN ('00000000-0000-7000-8000-000000000117', '00000000-0000-7000-8000-000000000118')"));
        Assert.False(await ExistsAsync("SELECT 1 WHERE to_regclass('assessment.tests') IS NOT NULL OR to_regclass('assessment.reserved_questions') IS NOT NULL"));
        Assert.False(await ExistsAsync("SELECT 1 FROM identity.permissions WHERE code IN ('exam.manage', 'exam.grade')"));
        Assert.False(await ExistsAsync(practiceRefusesReserved));
        Assert.True(await ExistsAsync("SELECT 1 FROM pg_proc WHERE proname = 'attempt_questions_before_insert'"));
        Assert.False(await ExistsAsync("SELECT 1 FROM pg_proc WHERE proname IN ('tests_before_insert', 'tests_before_update', 'test_children_require_draft', 'reserved_questions_before_write', 'test_attempts_before_insert', 'test_attempts_before_update')"));

        await migrator.MigrateAsync();

        Assert.True(await ExistsAsync(tables));
        Assert.True(await ExistsAsync(permissions));
        Assert.True(await ExistsAsync(practiceRefusesReserved));
    }

    [Fact]
    public async Task CqQuestions_RollBackToTheMcqOnlyRules_WithoutTheirTablesOrTriggers_AndCanBeReapplied()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var migrator = scope.ServiceProvider.GetRequiredService<AppDbContext>().GetService<IMigrator>();
        const string tables =
            "SELECT 1 WHERE to_regclass('content.cq_parts') IS NOT NULL AND to_regclass('content.cq_part_prompts') IS NOT NULL " +
            "AND to_regclass('content.cq_part_answers') IS NOT NULL";
        const string cqType = "SELECT 1 FROM pg_constraint WHERE conname = 'ck_items_content_type' AND pg_get_constraintdef(oid) LIKE '%CqQuestion%'";
        const string detailsForCq = "SELECT 1 FROM pg_proc WHERE proname = 'question_rows_require_draft' AND prosrc LIKE '%CqQuestion%'";
        const string cqFunctions = "SELECT 1 FROM pg_proc WHERE proname IN ('cq_rows_require_draft', 'versions_cq_question_complete')";

        await migrator.MigrateAsync(TestsMigration);

        Assert.False(await ExistsAsync("SELECT 1 WHERE to_regclass('content.cq_parts') IS NOT NULL OR to_regclass('content.cq_part_answers') IS NOT NULL"));
        Assert.False(await ExistsAsync(cqType));
        Assert.False(await ExistsAsync(detailsForCq));
        Assert.True(await ExistsAsync("SELECT 1 FROM pg_proc WHERE proname = 'question_rows_require_draft' AND prosrc LIKE '%McqQuestion items only%'"));
        Assert.False(await ExistsAsync(cqFunctions));

        await migrator.MigrateAsync();

        Assert.True(await ExistsAsync(tables));
        Assert.True(await ExistsAsync(cqType));
        Assert.True(await ExistsAsync(detailsForCq));
        Assert.True(await ExistsAsync(cqFunctions));
    }

    [Fact]
    public async Task CqGrading_RollsBackToTheL61TestRules_WithoutItsTablesOrFunction_AndCanBeReapplied()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var migrator = scope.ServiceProvider.GetRequiredService<AppDbContext>().GetService<IMigrator>();
        const string tables =
            "SELECT 1 WHERE to_regclass('assessment.test_attempt_cq_parts') IS NOT NULL AND to_regclass('assessment.test_attempt_graders') IS NOT NULL " +
            "AND to_regclass('assessment.test_result_releases') IS NOT NULL";
        const string anyTable =
            "SELECT 1 WHERE to_regclass('assessment.test_attempt_cq_parts') IS NOT NULL OR to_regclass('assessment.test_attempt_graders') IS NOT NULL " +
            "OR to_regclass('assessment.test_result_releases') IS NOT NULL";
        const string modelAnswers = "SELECT 1 FROM pg_proc WHERE proname = 'released_cq_model_answers'";
        const string cqInTests = "SELECT 1 FROM pg_proc WHERE proname = 'test_children_require_draft' AND prosrc LIKE '%CqQuestion%'";
        const string emptyOrder = "SELECT 1 FROM pg_constraint WHERE conname = 'ck_test_attempt_answers_cq_ungraded'";

        await migrator.MigrateAsync(CqQuestionsMigration);

        Assert.False(await ExistsAsync(anyTable));
        Assert.False(await ExistsAsync(modelAnswers));
        Assert.False(await ExistsAsync(cqInTests));
        Assert.False(await ExistsAsync(emptyOrder));
        Assert.False(await ExistsAsync("SELECT 1 FROM pg_proc WHERE proname LIKE 'test_attempt_cq_parts%' OR proname LIKE 'test_attempt_graders%' OR proname LIKE 'test_result_releases%'"));
        Assert.True(await ExistsAsync("SELECT 1 FROM pg_proc WHERE proname = 'tests_before_update' AND prosrc NOT LIKE '%CqQuestion%'"));
        Assert.True(await ExistsAsync("SELECT 1 FROM pg_constraint WHERE conname = 'ck_test_attempt_answers_option_order' AND pg_get_constraintdef(oid) NOT LIKE '%= 0%'"));

        await migrator.MigrateAsync();

        Assert.True(await ExistsAsync(tables));
        Assert.True(await ExistsAsync(modelAnswers));
        Assert.True(await ExistsAsync(cqInTests));
        Assert.True(await ExistsAsync(emptyOrder));
    }

    [Fact]
    public async Task Revision_RollsBackWithoutItsTablesOrTriggers_AndCanBeReapplied()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var migrator = scope.ServiceProvider.GetRequiredService<AppDbContext>().GetService<IMigrator>();
        const string tables =
            "SELECT 1 WHERE to_regclass('assessment.revision_attempts') IS NOT NULL AND to_regclass('assessment.revision_attempt_questions') IS NOT NULL";
        const string anyTable =
            "SELECT 1 WHERE to_regclass('assessment.revision_attempts') IS NOT NULL OR to_regclass('assessment.revision_attempt_questions') IS NOT NULL";
        const string functions = "SELECT 1 FROM pg_proc WHERE proname LIKE 'revision_attempt%'";

        await migrator.MigrateAsync(VideoStatusSyncMigration);

        Assert.False(await ExistsAsync(anyTable));
        Assert.False(await ExistsAsync(functions));
        Assert.True(await ExistsAsync("SELECT 1 FROM pg_proc WHERE proname = 'attempt_questions_before_insert'"));

        await migrator.MigrateAsync();

        Assert.True(await ExistsAsync(tables));
        Assert.True(await ExistsAsync(functions));
    }

    [Fact]
    public async Task StudentTools_RefusesRollbackWithStudentData_RollsBackWithoutItsSchema_AndCanBeReapplied()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var migrator = scope.ServiceProvider.GetRequiredService<AppDbContext>().GetService<IMigrator>();
        const string schema = "SELECT 1 FROM pg_namespace WHERE nspname = 'student_tools'";
        const string tables =
            "SELECT 1 WHERE to_regclass('student_tools.bookmarks') IS NOT NULL AND to_regclass('student_tools.notes') IS NOT NULL";
        const string functions = "SELECT 1 FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace WHERE n.nspname = 'student_tools'";

        // A Student's bookmark of a class-wide lesson: the rollback is refused and changes nothing.
        var author = await TestAccounts.CreateAsync(factory);
        var student = await TestAccounts.CreateAsync(factory, SystemRoles.Student);
        var classId = AcademicReferenceData.ClassId(9);
        var itemId = Guid.NewGuid();
        await ExecuteAsync(factory.PostgresConnectionString, $"""
            BEGIN;
            INSERT INTO content.items (id, class_id, anchor_kind, subject_id, chapter_id, topic_id, subtopic_id, content_type, status, created_by, created_at)
            VALUES ('{itemId}', '{classId}', 'Class', NULL, NULL, NULL, NULL, 'TextNote', 'Active', '{author.Id}', now());
            INSERT INTO content.versions (id, item_id, number, state, author_id, source_version_id, created_at)
            VALUES ('{Guid.NewGuid()}', '{itemId}', 1, 'Draft', '{author.Id}', NULL, now());
            INSERT INTO student_tools.bookmarks (id, student_id, target_kind, content_item_id, class_id, created_at)
            VALUES ('{Guid.NewGuid()}', '{student.Id}', 'Lesson', '{itemId}', '{classId}', now());
            COMMIT;
            """);
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(RevisionMigration));
        Assert.Contains("cannot be rolled back", refused.MessageText, StringComparison.Ordinal);
        Assert.True(await ExistsAsync(tables));
        Assert.True(await ExistsAsync(functions));

        await ExecuteAsync(factory.PostgresConnectionString, "DELETE FROM student_tools.bookmarks");
        await migrator.MigrateAsync(RevisionMigration);

        Assert.False(await ExistsAsync(schema));
        Assert.False(await ExistsAsync(functions));
        Assert.True(await ExistsAsync("SELECT 1 WHERE to_regclass('assessment.revision_attempts') IS NOT NULL"));

        await migrator.MigrateAsync();

        Assert.True(await ExistsAsync(tables));
        Assert.True(await ExistsAsync(functions));
    }

    private async Task<bool> ExistsAsync(string sql, string? connectionString = null) =>
        (await ListAsync(sql, connectionString)).Count > 0;

    private async Task<List<string>> ListAsync(string sql, string? connectionString = null)
    {
        await using var connection = new NpgsqlConnection(connectionString ?? factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        while (await reader.ReadAsync())
        {
            values.Add(reader.IsDBNull(0) ? "1" : reader.GetValue(0).ToString()!);
        }

        return values;
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
