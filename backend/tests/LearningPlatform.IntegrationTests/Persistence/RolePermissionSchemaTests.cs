using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Persistence;

/// <summary>Own container: these tests roll the role-permission migration back and forth.</summary>
public sealed class RolePermissionSchemaApiFactory : ContainersApiFactory;

/// <summary>
/// S2.1a, migration <c>Identity_RolePermissions</c>, against a disposable database only. The database itself must
/// enforce the approved rules, so every check here uses direct SQL (no application code):
/// <list type="bullet">
/// <item>the seed is exactly the code catalog (fixed ids R7, groups and descriptions R2, delegability N2/R1);</item>
/// <item>mappings exist only for AcademicAdmin and Marketing (R6) and only for delegable permissions (N1);</item>
/// <item>Up, Down and Up again work and touch nothing else.</item>
/// </list>
/// Every write runs in a transaction that is rolled back, so the tests are independent of each other.
/// </summary>
public sealed class RolePermissionSchemaTests(RolePermissionSchemaApiFactory factory) : IClassFixture<RolePermissionSchemaApiFactory>
{
    private const string SessionStampMigration = "20261105062942_Identity_SessionSecurityStamp";
    private const string RolePermissionsMigration = "20261111173147_Identity_RolePermissions";

    /// <summary>PostgreSQL SQLSTATE <c>generated_always</c> (no named constant in Npgsql).</summary>
    private const string GeneratedAlways = "428C9";

    public static TheoryData<Guid> AssignableRoles => new() { SystemRoles.AcademicAdminId, SystemRoles.MarketingId };

    public static TheoryData<Guid, string> DelegableGrants => Grants(delegable: true);

    public static TheoryData<Guid, string> NonDelegableGrants => Grants(delegable: false);

    public static TheoryData<Guid> RolesWithoutStoredPermissions => new()
    {
        SystemRoles.SuperAdminId,
        SystemRoles.StudentId,
        new Guid("00000000-0000-7000-8000-000000000999"), // no such role
    };

    [Fact]
    public async Task Seed_IsExactlyTheCodeCatalog()
    {
        var expected = Permissions.Catalog
            .Select(entry => $"{entry.Id}|{entry.Code}|{entry.Group}|{entry.IsDelegable}|{entry.Description}")
            .OrderBy(row => row, StringComparer.Ordinal)
            .ToList();

        var actual = await ListAsync(
            "SELECT id::text || '|' || code || '|' || \"group\" || '|' || CASE WHEN is_delegable THEN 'True' ELSE 'False' END || '|' || description FROM identity.permissions");

        Assert.Equal(expected, actual.OrderBy(row => row, StringComparer.Ordinal).ToList());
        Assert.Equal(new[] { Permissions.UsersManageStatus, Permissions.UsersRead, Permissions.MarketingManage, Permissions.AcademicManage, Permissions.AcademicPublish }.Order(StringComparer.Ordinal),
            (await ListAsync("SELECT code FROM identity.permissions WHERE is_delegable")).Order(StringComparer.Ordinal));
        Assert.Equal(["false"], await ListAsync($"SELECT is_delegable::text FROM identity.permissions WHERE code = '{Permissions.AuditRead}'"));
    }

    [Fact]
    public async Task Mappings_StartEmpty()
    {
        Assert.Equal(["0"], await ListAsync("SELECT count(*)::text FROM identity.role_permissions"));
    }

    [Theory]
    [MemberData(nameof(DelegableGrants))]
    public async Task DelegableMapping_ForAcademicAdminOrMarketing_IsAccepted(Guid roleId, string code)
    {
        await using var connection = await OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        await ExecuteAsync(connection, transaction, InsertMapping(roleId, code));

        Assert.Equal(["true"], await ListAsync(connection, transaction,
            $"SELECT is_delegable::text FROM identity.role_permissions WHERE role_id = '{roleId}' AND permission_id = {PermissionId(code)}"));
        await transaction.RollbackAsync();
    }

    [Theory]
    [MemberData(nameof(RolesWithoutStoredPermissions))]
    public async Task Mapping_ForSuperAdminStudentOrAnyOtherRole_IsRejected(Guid roleId)
    {
        var error = await FailsAsync(InsertMapping(roleId, Permissions.UsersRead));

        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        Assert.Equal("ck_role_permissions_role_id", error.ConstraintName);
    }

    [Theory]
    [MemberData(nameof(NonDelegableGrants))]
    public async Task Mapping_OfANonDelegablePermission_IsRejected(Guid roleId, string code)
    {
        var error = await FailsAsync(InsertMapping(roleId, code));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, error.SqlState);
        Assert.Equal("fk_role_permissions_permissions_delegable", error.ConstraintName);
    }

    [Fact]
    public async Task Mapping_OfAnUnknownPermission_IsRejected()
    {
        var error = await FailsAsync(
            $"INSERT INTO identity.role_permissions (role_id, permission_id) VALUES ('{SystemRoles.AcademicAdminId}', '{Guid.NewGuid()}')");

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, error.SqlState);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    public async Task Mapping_CannotSetItsDelegableFlag(string value)
    {
        var error = await FailsAsync(
            "INSERT INTO identity.role_permissions (role_id, permission_id, is_delegable) " +
            $"VALUES ('{SystemRoles.AcademicAdminId}', {PermissionId(Permissions.SessionsManage)}, {value})");

        Assert.Equal(GeneratedAlways, error.SqlState);
    }

    [Fact]
    public async Task Mapping_CannotBeStoredTwice()
    {
        var mapping = InsertMapping(SystemRoles.MarketingId, Permissions.MarketingManage);

        var error = await FailsAsync(mapping, mapping);

        Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
    }

    [Fact]
    public async Task GrantedPermission_CannotBeDeletedOrMadeNonDelegable()
    {
        var mapping = InsertMapping(SystemRoles.AcademicAdminId, Permissions.UsersRead);

        var deleted = await FailsAsync(mapping, $"DELETE FROM identity.permissions WHERE code = '{Permissions.UsersRead}'");
        var reclassified = await FailsAsync(mapping, $"UPDATE identity.permissions SET is_delegable = false WHERE code = '{Permissions.UsersRead}'");

        // ON DELETE RESTRICT reports restrict_violation; the update hits the composite foreign key (no action).
        Assert.Equal(PostgresErrorCodes.RestrictViolation, deleted.SqlState);
        Assert.Equal("fk_role_permissions_permissions_delegable", deleted.ConstraintName);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, reclassified.SqlState);
        Assert.Equal("fk_role_permissions_permissions_delegable", reclassified.ConstraintName);
    }

    [Fact]
    public async Task UpDownUp_CreatesAndRemovesOnlyTheTwoTables()
    {
        // Measured at M1 (later migrations rolled back first, restored at the end for the other tests).
        await MigrateAsync(RolePermissionsMigration);
        var before = await SchemaOutsideTheNewTablesAsync();

        await MigrateAsync(SessionStampMigration);

        Assert.False(await ExistsAsync("SELECT 1 WHERE to_regclass('identity.permissions') IS NOT NULL"));
        Assert.False(await ExistsAsync("SELECT 1 WHERE to_regclass('identity.role_permissions') IS NOT NULL"));
        Assert.DoesNotContain(RolePermissionsMigration, await ListAsync("SELECT migration_id FROM public.__ef_migrations_history"));
        Assert.Equal(before, await SchemaOutsideTheNewTablesAsync());
        Assert.Equal(["4"], await ListAsync("SELECT count(*)::text FROM identity.roles"));

        await MigrateAsync(RolePermissionsMigration);

        Assert.Contains(RolePermissionsMigration, await ListAsync("SELECT migration_id FROM public.__ef_migrations_history"));
        Assert.Equal(["8"], await ListAsync("SELECT count(*)::text FROM identity.permissions"));
        Assert.Equal(["0"], await ListAsync("SELECT count(*)::text FROM identity.role_permissions"));
        Assert.Equal(before, await SchemaOutsideTheNewTablesAsync());

        // Back to the latest migration (M3 Academic_Initial adds the academic permissions) for the other tests.
        await MigrateAsync(null);
    }

    private static TheoryData<Guid, string> Grants(bool delegable)
    {
        var data = new TheoryData<Guid, string>();
        foreach (var roleId in RolePermission.AssignableRoleIds)
        {
            foreach (var entry in Permissions.Catalog.Where(entry => entry.IsDelegable == delegable))
            {
                data.Add(roleId, entry.Code);
            }
        }

        return data;
    }

    private static string PermissionId(string code) => $"'{Permissions.Catalog.Single(entry => entry.Code == code).Id}'";

    private static string InsertMapping(Guid roleId, string code) =>
        $"INSERT INTO identity.role_permissions (role_id, permission_id) VALUES ('{roleId}', {PermissionId(code)})";

    /// <summary>Every column, constraint and trigger outside the two new tables (they must stay unchanged).</summary>
    private Task<List<string>> SchemaOutsideTheNewTablesAsync() => ListAsync(
        """
        SELECT 'c|' || table_schema || '.' || table_name || '.' || column_name || '|' || data_type || '|' || is_nullable
        FROM information_schema.columns
        WHERE table_schema IN ('identity', 'audit', 'platform') AND table_name NOT IN ('permissions', 'role_permissions')
        UNION ALL
        SELECT 'k|' || conrelid::regclass::text || '|' || conname FROM pg_constraint
        WHERE connamespace IN ('identity'::regnamespace, 'audit'::regnamespace, 'platform'::regnamespace)
          AND conrelid::regclass::text NOT IN ('identity.permissions', 'identity.role_permissions')
        UNION ALL
        SELECT 't|' || tgname FROM pg_trigger WHERE NOT tgisinternal
        ORDER BY 1
        """);

    private async Task MigrateAsync(string? target)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().GetService<IMigrator>().MigrateAsync(target);
    }

    /// <summary>Runs the statements in one transaction (rolled back) and returns the error of the failing one.</summary>
    private async Task<PostgresException> FailsAsync(params string[] statements)
    {
        await using var connection = await OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            foreach (var statement in statements)
            {
                await ExecuteAsync(connection, transaction, statement);
            }
        }
        catch (PostgresException error)
        {
            return error;
        }

        await transaction.RollbackAsync();
        throw new Xunit.Sdk.XunitException("Expected the database to reject the last statement, but every statement succeeded.");
    }

    private async Task<bool> ExistsAsync(string sql) => (await ListAsync(sql)).Count > 0;

    private async Task<List<string>> ListAsync(string sql)
    {
        await using var connection = await OpenAsync();
        return await ListAsync(connection, null, sql);
    }

    private static async Task<List<string>> ListAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        while (await reader.ReadAsync())
        {
            values.Add(reader.IsDBNull(0) ? "<null>" : reader.GetValue(0).ToString()!);
        }

        return values;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        return connection;
    }
}
