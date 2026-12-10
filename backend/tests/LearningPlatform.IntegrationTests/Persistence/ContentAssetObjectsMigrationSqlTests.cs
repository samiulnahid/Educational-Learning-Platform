using LearningPlatform.Infrastructure.Persistence.Migrations;

namespace LearningPlatform.IntegrationTests.Persistence;

/// <summary>
/// OB-61 review fix M2 (no database needed): the OB-61 migration locks content.version_assets against every writer
/// before it backfills the tracking table and before it creates the triggers, so no asset row can appear in between.
/// The lock lasts until the migration's transaction commits (EF Core runs each migration in one transaction).
/// </summary>
public sealed class ContentAssetObjectsMigrationSqlTests
{
    private const string Lock = "LOCK TABLE content.version_assets IN SHARE ROW EXCLUSIVE MODE;";

    [Fact]
    public void Up_LocksVersionAssets_AsItsFirstStatement_BeforeTheBackfillAndTheTriggers()
    {
        var statements = string.Join('\n', ContentAssetObjectsSql.Up.Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith("--", StringComparison.Ordinal)));

        Assert.StartsWith(Lock, statements, StringComparison.Ordinal);
        Assert.Equal(1, Count(ContentAssetObjectsSql.Up, "LOCK TABLE"));

        var locked = ContentAssetObjectsSql.Up.IndexOf(Lock, StringComparison.Ordinal);
        var backfill = ContentAssetObjectsSql.Up.IndexOf("INSERT INTO content.asset_objects", StringComparison.Ordinal);
        var firstTrigger = ContentAssetObjectsSql.Up.IndexOf("CREATE TRIGGER", StringComparison.Ordinal);
        Assert.True(backfill > locked, "the backfill must run after the lock");
        Assert.True(firstTrigger > locked, "the triggers must be created after the lock");
        // No statement ends the transaction early (which would release the lock).
        Assert.DoesNotContain(statements.Split('\n'), line =>
            line.StartsWith("COMMIT", StringComparison.OrdinalIgnoreCase) || line.StartsWith("ROLLBACK", StringComparison.OrdinalIgnoreCase));
    }

    private static int Count(string text, string value)
    {
        var count = 0;
        for (var at = text.IndexOf(value, StringComparison.Ordinal); at >= 0; at = text.IndexOf(value, at + 1, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
