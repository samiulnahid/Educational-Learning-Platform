using LearningPlatform.Infrastructure.Identity;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Identity;

/// <summary>
/// Regression tests for the S1.2 Identity model/schema drift (approved option (a)): registering
/// Identity's services gave five columns a maximum length that <c>Identity_Initial</c> does not have.
/// The model must match the last migration with and without Identity's options in DI, and the
/// migrated database must have exactly the column types the model expects.
/// </summary>
public sealed class IdentityModelDriftTests(ContainersApiFactory factory) : IClassFixture<ContainersApiFactory>
{
    private static readonly (Type Entity, string Property)[] PinnedTextColumns =
    [
        (typeof(ApplicationUser), nameof(ApplicationUser.PhoneNumber)),
        (typeof(IdentityUserLogin<Guid>), nameof(IdentityUserLogin<Guid>.LoginProvider)),
        (typeof(IdentityUserLogin<Guid>), nameof(IdentityUserLogin<Guid>.ProviderKey)),
        (typeof(IdentityUserToken<Guid>), nameof(IdentityUserToken<Guid>.LoginProvider)),
        (typeof(IdentityUserToken<Guid>), nameof(IdentityUserToken<Guid>.Name)),
    ];

    [Fact]
    public async Task Model_WithIdentityServicesRegistered_HasNoPendingChanges()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.NotNull(scope.ServiceProvider.GetService<UserManager<ApplicationUser>>());
        Assert.False(db.Database.HasPendingModelChanges());
        AssertPinnedColumnsAreText(db.Model);
    }

    [Fact]
    public void Model_WithoutDependencyInjection_HasNoPendingChanges()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(ApiFactory.UnreachablePostgres, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "public"))
            .UseSnakeCaseNamingConvention()
            .Options;
        using var db = new AppDbContext(options);

        Assert.False(db.Database.HasPendingModelChanges());
        AssertPinnedColumnsAreText(db.Model);
    }

    /// <summary>Every mapped column of the migrated database has the type, nullability and length the model expects.</summary>
    [Fact]
    public async Task MigratedDatabase_MatchesTheModel_ForEveryMappedColumn()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var model = scope.ServiceProvider.GetRequiredService<AppDbContext>().GetService<IDesignTimeModel>().Model;
        var actual = await ReadDatabaseColumnsAsync();

        var expected = new List<(string Column, string Type, bool Nullable)>();
        foreach (var entityType in model.GetEntityTypes())
        {
            var table = StoreObjectIdentifier.Create(entityType, StoreObjectType.Table);
            if (table is null)
            {
                continue;
            }

            foreach (var property in entityType.GetProperties())
            {
                var column = property.GetColumnName(table.Value);
                if (column is not null)
                {
                    expected.Add(($"{table.Value.Schema ?? "public"}.{table.Value.Name}.{column}", property.GetColumnType(), property.IsColumnNullable(table.Value)));
                }
            }
        }

        var mismatches = expected
            .Where(column => !actual.TryGetValue(column.Column, out var db) || db.Type != column.Type || db.Nullable != column.Nullable)
            .Select(column => $"{column.Column}: model {column.Type} nullable={column.Nullable}, database "
                + (actual.TryGetValue(column.Column, out var db) ? $"{db.Type} nullable={db.Nullable}" : "missing"))
            .ToList();

        Assert.NotEmpty(expected);
        Assert.Empty(mismatches);
    }

    private static void AssertPinnedColumnsAreText(IModel model)
    {
        foreach (var (entity, propertyName) in PinnedTextColumns)
        {
            var property = model.FindEntityType(entity)!.FindProperty(propertyName)!;
            Assert.Null(property.GetMaxLength());
            Assert.Equal("text", property.GetColumnType());
        }
    }

    private async Task<Dictionary<string, (string Type, bool Nullable)>> ReadDatabaseColumnsAsync()
    {
        const string sql = """
            SELECT n.nspname || '.' || c.relname || '.' || a.attname,
                   format_type(a.atttypid, a.atttypmod),
                   NOT a.attnotnull
            FROM pg_attribute a
            JOIN pg_class c ON c.oid = a.attrelid
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE c.relkind = 'r' AND NOT a.attisdropped
              AND n.nspname NOT IN ('pg_catalog', 'information_schema')
              -- user columns, plus the system column xmin where the model maps it as a concurrency token (L1.1)
              AND (a.attnum > 0 OR a.attname = 'xmin')
            """;

        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var columns = new Dictionary<string, (string, bool)>(StringComparer.Ordinal);
        while (await reader.ReadAsync())
        {
            columns[reader.GetString(0)] = (reader.GetString(1), reader.GetBoolean(2));
        }

        return columns;
    }
}
