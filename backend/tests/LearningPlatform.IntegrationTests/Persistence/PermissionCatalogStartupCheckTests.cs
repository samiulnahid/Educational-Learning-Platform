using System.Net;
using LearningPlatform.Infrastructure.Identity.Authorization;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Persistence;

/// <summary>Own container: each test creates its own database on it.</summary>
public sealed class PermissionCatalogStartupCheckContainer : ContainersApiFactory;

/// <summary>
/// S2.1b (approved R5): the API compares the code catalog with <c>identity.permissions</c> (ids, codes, groups,
/// descriptions, delegability) when it starts. Against a reachable database whose catalog is missing or differs it
/// refuses to start with a safe message; against an unreachable database it starts (and fails closed per request,
/// as in S1). Every case uses a fresh database on a disposable container.
/// </summary>
public sealed class PermissionCatalogStartupCheckTests(PermissionCatalogStartupCheckContainer container)
    : IClassFixture<PermissionCatalogStartupCheckContainer>
{
    private const string SessionStampMigration = "20261105062942_Identity_SessionSecurityStamp";
    private const string TwoFactorMigration = "20261112115626_Identity_TwoFactor";

    [Fact]
    public async Task MatchingCatalog_Starts()
    {
        var connectionString = await NewDatabaseAsync(migrate: true);
        await using var api = new StartupCheckHost(connectionString);

        using var client = api.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
    }

    [Fact]
    public async Task MissingPermissionTable_StopsStartup_AndNamesTheMigration()
    {
        var connectionString = await NewDatabaseAsync(migrate: true, target: SessionStampMigration);

        var error = await StartupFailureAsync(connectionString);

        Assert.Contains("identity.permissions does not exist", error.Message, StringComparison.Ordinal);
        Assert.Contains("Identity_RolePermissions", error.Message, StringComparison.Ordinal);
        AssertSafe(error, connectionString);
    }

    [Theory]
    [InlineData("UPDATE identity.permissions SET description = 'Changed.' WHERE code = 'users.read'", "users.read: description differ")]
    [InlineData("UPDATE identity.permissions SET \"group\" = 'other' WHERE code = 'roles.manage'", "roles.manage: group differ")]
    [InlineData("UPDATE identity.permissions SET is_delegable = true WHERE code = 'audit.read'", "audit.read: delegability differ")]
    [InlineData("UPDATE identity.permissions SET code = 'users.renamed' WHERE code = 'users.invite'", "users.invite: code differ")]
    [InlineData("DELETE FROM identity.permissions WHERE code = 'settings.manage'", "settings.manage: missing")]
    [InlineData("INSERT INTO identity.permissions (id, code, \"group\", is_delegable, description) VALUES ('00000000-0000-7000-8000-000000000199', 'extra.code', 'extra', false, 'Extra.')", "extra.code: not in the application's catalog")]
    // OB-59: the stored per-role policy must match the catalog.
    [InlineData("INSERT INTO identity.permission_role_eligibility (permission_id, role_id) VALUES ('00000000-0000-7000-8000-000000000109', '00000000-0000-7000-8000-000000000003')", "academic.manage: delegation roles differ")]
    [InlineData("DELETE FROM identity.permission_role_eligibility WHERE permission_id = '00000000-0000-7000-8000-000000000101'", "users.read: delegation roles differ")]
    public async Task DifferentCatalog_StopsStartup_AndNamesTheDifference(string change, string expected)
    {
        var connectionString = await NewDatabaseAsync(migrate: true);
        await ExecuteAsync(connectionString, change);

        var error = await StartupFailureAsync(connectionString);

        Assert.Contains("does not match the application's catalog", error.Message, StringComparison.Ordinal);
        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
        AssertSafe(error, connectionString);
    }

    /// <summary>
    /// L1.1: a database migrated only to M2 lacks the two academic permissions of M3, so the current build refuses to
    /// start (the reverse case, an older 8-entry build against an M3 database, is the "not in the application's
    /// catalog" case above).
    /// </summary>
    [Fact]
    public async Task DatabaseWithoutM3_StopsStartup_AndNamesTheAcademicPermissions()
    {
        var connectionString = await NewDatabaseAsync(migrate: true, target: TwoFactorMigration);

        var error = await StartupFailureAsync(connectionString);

        Assert.Contains("academic.manage: missing", error.Message, StringComparison.Ordinal);
        Assert.Contains("academic.publish: missing", error.Message, StringComparison.Ordinal);
        AssertSafe(error, connectionString);
    }

    /// <summary>OB-59: a database without the per-role policy table (before its migration) stops the current build.</summary>
    [Fact]
    public async Task DatabaseWithoutTheOb59Migration_StopsStartup_AndNamesTheMissingPolicy()
    {
        var connectionString = await NewDatabaseAsync(migrate: true, target: "20261113091934_Academic_Initial");

        var error = await StartupFailureAsync(connectionString);

        Assert.Contains("permission_role_eligibility: missing", error.Message, StringComparison.Ordinal);
        Assert.Contains("Identity_PermissionRoleEligibility", error.Message, StringComparison.Ordinal);
        AssertSafe(error, connectionString);
    }

    /// <summary>S4.1b: a database at M4a (without M4b) lacks <c>users.manage-class-access</c> and stops the current build.</summary>
    [Fact]
    public async Task DatabaseWithoutM4b_StopsStartup_AndNamesTheClassAccessPermission()
    {
        var connectionString = await NewDatabaseAsync(migrate: true, target: "20261119111027_Identity_StudentDeclaredClass");

        var error = await StartupFailureAsync(connectionString);

        Assert.Contains("users.manage-class-access: missing", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("permission_role_eligibility", error.Message, StringComparison.Ordinal);
        AssertSafe(error, connectionString);
    }

    [Fact]
    public async Task UnreachableDatabase_StillStarts()
    {
        // The existing database-free host: the check cannot run, so it logs a warning and startup continues.
        await using var api = new ApiFactory();
        using var client = api.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
    }

    private static async Task<PermissionCatalogMismatchException> StartupFailureAsync(string connectionString)
    {
        await using var api = new StartupCheckHost(connectionString);
        var thrown = Assert.ThrowsAny<Exception>(() => api.Services);
        for (Exception? current = thrown; current is not null; current = current.InnerException)
        {
            if (current is PermissionCatalogMismatchException mismatch)
            {
                return mismatch;
            }
        }

        throw new Xunit.Sdk.XunitException($"Startup failed with {thrown.GetType().Name}, not the catalog check: {thrown.Message}");
    }

    /// <summary>The message names codes and fields only: no connection details or credentials.</summary>
    private static void AssertSafe(Exception error, string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        Assert.DoesNotContain(builder.Password!, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(builder.Database!, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Host=", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Password", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<string> NewDatabaseAsync(bool migrate, string? target = null)
    {
        var name = $"catalog_{Guid.NewGuid():N}";
        await ExecuteAsync(container.PostgresConnectionString, $"CREATE DATABASE {name}");
        var connectionString = new NpgsqlConnectionStringBuilder(container.PostgresConnectionString) { Database = name }.ConnectionString;
        if (migrate)
        {
            await ContainersApiFactory.MigrateAsync(connectionString, target);
        }

        return connectionString;
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>The API host against one specific database (Redis unreachable; not needed here).</summary>
    private sealed class StartupCheckHost(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Postgres", connectionString);
            builder.UseSetting("ConnectionStrings:Redis", ApiFactory.UnreachableRedis);
            ApiFactory.UseTestDataProtectionCertificate(builder);
            ApiFactory.UseTestJwtSigningKey(builder);
            ApiFactory.UseTestFrontendOrigin(builder);
        }
    }
}
