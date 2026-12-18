using LearningPlatform.Domain.Academic;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Persistence;

/// <summary>Own container: the test rolls the schema back and forth with content rows in it.</summary>
public sealed class LessonStructureMigrationApiFactory : ContainersApiFactory;

/// <summary>
/// <c>Content_LessonStructure</c> (L2.1) against a DISPOSABLE database only: rolled back, it leaves the earlier trigger
/// functions and no new column; re-applied over content written before it, it numbers each anchor's Active items by
/// creation (Archived items keep 0), makes every existing lesson version a Note (a published one too, past the version
/// trigger), leaves question versions without a kind and drops the temporary default; and a rollback is refused while
/// an authored kind other than Note exists.
/// </summary>
public sealed class LessonStructureMigrationTests(LessonStructureMigrationApiFactory factory) : IClassFixture<LessonStructureMigrationApiFactory>
{
    private const string CqGradingMigration = "20261215063011_Assessment_CqGrading";
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);

    [Fact]
    public async Task LessonStructure_RollsBack_BackfillsOnReapply_AndRefusesARollbackThatWouldLoseKinds()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var migrator = scope.ServiceProvider.GetRequiredService<AppDbContext>().GetService<IMigrator>();
        var author = (await TestAccounts.CreateAsync(factory)).Id;
        var reviewer = (await TestAccounts.CreateAsync(factory)).Id;
        const string columns =
            "SELECT count(*) FROM information_schema.columns WHERE table_schema = 'content' AND " +
            "((table_name = 'items' AND column_name = 'sort_order') OR (table_name = 'versions' AND column_name = 'kind'))";

        await migrator.MigrateAsync(CqGradingMigration);

        Assert.Equal("0", await SingleAsync(columns));
        Assert.Equal("0", await SingleAsync(
            "SELECT count(*) FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace WHERE n.nspname = 'content' " +
            "AND p.proname IN ('items_before_insert', 'items_before_update', 'versions_before_insert', 'versions_before_update') " +
            "AND (p.prosrc LIKE '%sort_order%' OR p.prosrc LIKE '%NEW.kind%')"));

        // Content as it was before L2.1: two lessons (one published), a question and an archived lesson on one class.
        var (first, firstVersion) = (Guid.NewGuid(), Guid.NewGuid());
        var (second, secondVersion) = (Guid.NewGuid(), Guid.NewGuid());
        var (question, questionVersion) = (Guid.NewGuid(), Guid.NewGuid());
        var archived = Guid.NewGuid();
        var decision = Guid.NewGuid();
        await ExecuteAsync($"""
            INSERT INTO content.items (id, class_id, anchor_kind, content_type, status, created_by, created_at)
            VALUES ('{first}', '{Class6}', 'Class', 'TextNote', 'Active', '{author}', now() - interval '4 minutes'),
                   ('{archived}', '{Class6}', 'Class', 'TextNote', 'Active', '{author}', now() - interval '3 minutes'),
                   ('{second}', '{Class6}', 'Class', 'TextNote', 'Active', '{author}', now() - interval '2 minutes'),
                   ('{question}', '{Class6}', 'Class', 'McqQuestion', 'Active', '{author}', now() - interval '1 minute');
            INSERT INTO content.versions (id, item_id, number, state, author_id, created_at)
            VALUES ('{firstVersion}', '{first}', 1, 'Draft', '{author}', now()),
                   ('{secondVersion}', '{second}', 1, 'Draft', '{author}', now()),
                   ('{questionVersion}', '{question}', 1, 'Draft', '{author}', now());
            INSERT INTO content.text_note_translations (version_id, language_code, title, body, created_at)
            VALUES ('{firstVersion}', 'bn', 'Title', 'Body', now());
            UPDATE content.items SET status = 'Archived', archived_by = '{author}', archived_at = now() WHERE id = '{archived}';
            """);
        await ExecuteAsync($"""
            UPDATE content.versions SET state = 'Submitted', submitted_at = now(), required_language_code = 'bn' WHERE id = '{firstVersion}';
            INSERT INTO content.version_decisions (id, version_id, author_id, actor_id, kind, created_at)
            VALUES ('{decision}', '{firstVersion}', '{author}', '{reviewer}', 'Approved', now());
            UPDATE content.versions SET state = 'Published', published_at = now(), approval_decision_id = '{decision}' WHERE id = '{firstVersion}';
            UPDATE content.items SET published_version_id = '{firstVersion}' WHERE id = '{first}';
            """);

        await migrator.MigrateAsync();

        Assert.Equal("2", await SingleAsync(columns));
        Assert.Equal($"{first}:1,{second}:2,{question}:3,{archived}:0", await SingleAsync(
            $"SELECT string_agg(id || ':' || sort_order, ',' ORDER BY sort_order = 0, sort_order) FROM content.items WHERE id IN ('{first}', '{second}', '{question}', '{archived}')"));
        Assert.Equal("Published:Note,Draft:Note,Draft:<null>", await SingleAsync(
            $"SELECT string_agg(state || ':' || coalesce(kind, '<null>'), ',' ORDER BY array_position(ARRAY['{firstVersion}', '{secondVersion}', '{questionVersion}']::uuid[], id)) " +
            $"FROM content.versions WHERE id IN ('{firstVersion}', '{secondVersion}', '{questionVersion}')"));
        Assert.Equal("<none>", await SingleAsync(
            "SELECT coalesce(column_default, '<none>') FROM information_schema.columns WHERE table_schema = 'content' AND table_name = 'items' AND column_name = 'sort_order'"));
        // The version trigger is enabled again.
        Assert.Equal("O", await SingleAsync("SELECT tgenabled::text FROM pg_trigger WHERE tgname = 'trg_versions_before_update'"));

        // An authored kind would be lost: the rollback is refused and nothing changes.
        await ExecuteAsync($"UPDATE content.versions SET kind = 'Example' WHERE id = '{secondVersion}'");
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(CqGradingMigration));
        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
        Assert.Equal("2", await SingleAsync(columns));
        Assert.Equal("Example", await SingleAsync($"SELECT kind FROM content.versions WHERE id = '{secondVersion}'"));

        // With only Notes again, it rolls back and re-applies.
        await ExecuteAsync($"UPDATE content.versions SET kind = 'Note' WHERE id = '{secondVersion}'");
        await migrator.MigrateAsync(CqGradingMigration);
        Assert.Equal("0", await SingleAsync(columns));
        await migrator.MigrateAsync();
        Assert.Equal("2", await SingleAsync(columns));
    }

    private async Task<string> SingleAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (await command.ExecuteScalarAsync())?.ToString() ?? "<null>";
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
