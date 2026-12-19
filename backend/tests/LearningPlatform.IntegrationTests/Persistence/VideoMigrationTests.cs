using LearningPlatform.Domain.Academic;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Persistence;

/// <summary>Own container: the test rolls the schema back and forth with content rows in it.</summary>
public sealed class VideoMigrationApiFactory : ContainersApiFactory;

/// <summary>
/// <c>Content_Videos</c> (L3.1) against a DISPOSABLE database only: rolled back, it leaves no video table, function,
/// trigger or constraint and the content type list as before; re-applied, everything is back (the status function not
/// executable by PUBLIC); and a rollback is refused, changing nothing, while a video lesson exists (they are never
/// deleted, so their reservations and links would be lost).
/// </summary>
public sealed class VideoMigrationTests(VideoMigrationApiFactory factory) : IClassFixture<VideoMigrationApiFactory>
{
    private const string LessonStructureMigration = "20261217172958_Content_LessonStructure";
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);

    private const string Objects =
        "SELECT (SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'content' AND c.relname IN ('videos', 'version_videos')) " +
        "|| '|' || (SELECT count(*) FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace WHERE n.nspname = 'content' " +
        "AND p.proname IN ('record_video_status', 'videos_before_insert', 'videos_before_update', 'version_videos_require_draft', 'versions_video_ready')) " +
        "|| '|' || (SELECT count(*) FROM pg_trigger WHERE tgname = 'trg_versions_video_ready') " +
        "|| '|' || (SELECT count(*) FROM pg_constraint WHERE conname = 'ck_items_video_anchor') " +
        "|| '|' || (SELECT count(*) FROM pg_constraint WHERE conname = 'ck_items_content_type' AND pg_get_constraintdef(oid) LIKE '%Video%')";

    [Fact]
    public async Task Videos_RollsBack_Reapplies_AndRefusesARollbackThatWouldLoseVideoLessons()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var migrator = scope.ServiceProvider.GetRequiredService<AppDbContext>().GetService<IMigrator>();
        var author = (await TestAccounts.CreateAsync(factory)).Id;
        Assert.Equal("2|5|1|1|1", await SingleAsync(Objects));

        await migrator.MigrateAsync(LessonStructureMigration);
        Assert.Equal("0|0|0|0|0", await SingleAsync(Objects));
        Assert.Equal("1", await SingleAsync("SELECT count(*) FROM pg_constraint WHERE conname = 'ck_items_content_type'"));

        await migrator.MigrateAsync();
        Assert.Equal("2|5|1|1|1", await SingleAsync(Objects));
        Assert.Equal("False", await SingleAsync(
            "SELECT EXISTS (SELECT 1 FROM pg_proc p CROSS JOIN LATERAL aclexplode(coalesce(p.proacl, acldefault('f', p.proowner))) x " +
            "WHERE p.proname = 'record_video_status' AND x.grantee = 0)"));

        // A video lesson (never deleted): the rollback is refused and nothing changes.
        var api = new AcademicTestClient(factory, factory.PostgresConnectionString);
        var topic = api.InsertChild("topics", "chapter_id", api.InsertChild("chapters", "subject_id", api.InsertSubject(Class6, $"L3M{Random.Shared.Next(10000, 99999)}")));
        await ExecuteAsync(
            "INSERT INTO content.items (id, class_id, anchor_kind, topic_id, content_type, status, created_by, created_at) " +
            $"VALUES ('{Guid.NewGuid()}', '{Class6}', 'Topic', '{topic}', 'Video', 'Active', '{author}', now())");
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(LessonStructureMigration));
        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
        Assert.Contains("Content_Videos cannot be rolled back", refused.MessageText, StringComparison.Ordinal);
        Assert.Equal("2|5|1|1|1", await SingleAsync(Objects));
        Assert.Equal("1", await SingleAsync("SELECT count(*) FROM content.items WHERE content_type = 'Video'"));
        Assert.Equal("20261218124144_Content_Videos", await SingleAsync("SELECT max(migration_id) FROM public.__ef_migrations_history"));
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
