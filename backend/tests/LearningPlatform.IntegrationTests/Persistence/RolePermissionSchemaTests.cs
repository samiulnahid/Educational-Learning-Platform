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
    private const string AcademicInitialMigration = "20261113091934_Academic_Initial";
    private const string EligibilityMigration = "20261119050312_Identity_PermissionRoleEligibility";

    /// <summary>PostgreSQL SQLSTATE <c>generated_always</c> (no named constant in Npgsql).</summary>
    private const string GeneratedAlways = "428C9";

    public static TheoryData<Guid> AssignableRoles => new() { SystemRoles.AcademicAdminId, SystemRoles.MarketingId };

    /// <summary>Delegable permissions for a role the per-role policy allows (OB-59).</summary>
    public static TheoryData<Guid, string> DelegableGrants => Grants(entry => entry.IsDelegable, eligibleOnly: true);

    public static TheoryData<Guid, string> NonDelegableGrants => Grants(entry => !entry.IsDelegable, eligibleOnly: false);

    /// <summary>Delegable permissions for a role the per-role policy does not allow (OB-59).</summary>
    public static TheoryData<Guid, string> IneligibleGrants => Grants(entry => entry.IsDelegable, eligibleOnly: false, ineligibleOnly: true);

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
        Assert.Equal(new[] { Permissions.UsersManageStatus, Permissions.UsersRead, Permissions.MarketingManage, Permissions.AcademicManage, Permissions.AcademicPublish, Permissions.ContentAuthor, Permissions.ContentReview, Permissions.ContentWithdraw, Permissions.ContentPreview, Permissions.QuizManage, Permissions.ExamManage, Permissions.ExamGrade }.Order(StringComparer.Ordinal),
            (await ListAsync("SELECT code FROM identity.permissions WHERE is_delegable")).Order(StringComparer.Ordinal));
        Assert.Equal(["false"], await ListAsync($"SELECT is_delegable::text FROM identity.permissions WHERE code = '{Permissions.AuditRead}'"));
    }

    [Fact]
    public async Task EligibilitySeed_IsExactlyTheCatalogPolicy()
    {
        // OB-59: one row per delegable permission and eligible role, and nothing else.
        var expected = Permissions.Catalog
            .SelectMany(entry => entry.DelegableTo.Select(roleId => $"{entry.Id}|{roleId}"))
            .Order(StringComparer.Ordinal)
            .ToList();

        var actual = await ListAsync("SELECT permission_id::text || '|' || role_id::text FROM identity.permission_role_eligibility");

        Assert.Equal(expected, actual.Order(StringComparer.Ordinal).ToList());
        Assert.Equal(["12"], await ListAsync("SELECT count(*)::text FROM identity.permission_role_eligibility"));
    }

    [Theory]
    [MemberData(nameof(IneligibleGrants))]
    public async Task Mapping_ForARoleThePolicyDoesNotAllow_IsRejected(Guid roleId, string code)
    {
        // OB-59: for example academic.manage or users.read for Marketing, marketing.manage for AcademicAdmin.
        var error = await FailsAsync(InsertMapping(roleId, code));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, error.SqlState);
        Assert.Equal("fk_role_permissions_permission_role_eligibility", error.ConstraintName);
    }

    [Theory]
    [InlineData("00000000-0000-7000-8000-000000000001")]
    [InlineData("00000000-0000-7000-8000-000000000004")]
    public async Task Eligibility_ForSuperAdminOrStudent_IsRejected(string roleId)
    {
        var error = await FailsAsync(
            $"INSERT INTO identity.permission_role_eligibility (permission_id, role_id) VALUES ({PermissionId(Permissions.UsersRead)}, '{roleId}')");

        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        Assert.Equal("ck_permission_role_eligibility_role_id", error.ConstraintName);
    }

    [Fact]
    public async Task UsedEligibility_CannotBeRemoved()
    {
        var mapping = InsertMapping(SystemRoles.AcademicAdminId, Permissions.AcademicManage);

        var error = await FailsAsync(mapping,
            $"DELETE FROM identity.permission_role_eligibility WHERE permission_id = {PermissionId(Permissions.AcademicManage)} AND role_id = '{SystemRoles.AcademicAdminId}'");

        Assert.Equal(PostgresErrorCodes.RestrictViolation, error.SqlState);
        Assert.Equal("fk_role_permissions_permission_role_eligibility", error.ConstraintName);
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

        // Both composite foreign keys reject it (N1 and OB-59); which one PostgreSQL reports first is not specified.
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, error.SqlState);
        Assert.Contains(error.ConstraintName, new[] { "fk_role_permissions_permissions_delegable", "fk_role_permissions_permission_role_eligibility" });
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

        // ON DELETE RESTRICT reports restrict_violation (from the mapping's or the eligibility's foreign key; which one
        // PostgreSQL reports first is not specified); the update hits the composite foreign key (no action).
        Assert.Equal(PostgresErrorCodes.RestrictViolation, deleted.SqlState);
        Assert.Contains(deleted.ConstraintName, new[]
        {
            "fk_role_permissions_permissions_delegable",
            "fk_permission_role_eligibility_permissions_permission_id",
        });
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

    private static TheoryData<Guid, string> Grants(Func<PermissionDefinition, bool> filter, bool eligibleOnly, bool ineligibleOnly = false)
    {
        var data = new TheoryData<Guid, string>();
        foreach (var roleId in RolePermission.AssignableRoleIds)
        {
            foreach (var entry in Permissions.Catalog.Where(filter))
            {
                if ((eligibleOnly && !entry.IsDelegableTo(roleId)) || (ineligibleOnly && entry.IsDelegableTo(roleId)))
                {
                    continue;
                }

                data.Add(roleId, entry.Code);
            }
        }

        return data;
    }

    [Fact]
    public async Task Ob59Migration_WithAStoredForbiddenGrant_FailsAndStops_NamingIt_AndAppliesNothing()
    {
        // Approved behaviour (OB-59): an existing grant the policy forbids stops the migration; nothing is removed.
        await MigrateAsync(AcademicInitialMigration); // before the policy existed, Marketing could hold academic.manage
        Assert.False(await ExistsAsync("SELECT 1 WHERE to_regclass('identity.permission_role_eligibility') IS NOT NULL"));
        await ExecuteCommittedAsync(InsertMapping(SystemRoles.MarketingId, Permissions.AcademicManage));
        await ExecuteCommittedAsync(InsertMapping(SystemRoles.AcademicAdminId, Permissions.UsersRead)); // allowed: must survive

        var error = await Assert.ThrowsAnyAsync<Exception>(() => MigrateAsync(null));

        Assert.Contains("OB-59", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("Marketing -> academic.manage", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("AcademicAdmin -> users.read", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(EligibilityMigration, await ListAsync("SELECT migration_id FROM public.__ef_migrations_history"));
        Assert.False(await ExistsAsync("SELECT 1 WHERE to_regclass('identity.permission_role_eligibility') IS NOT NULL"));
        Assert.Equal(["2"], await ListAsync("SELECT count(*)::text FROM identity.role_permissions"));

        // After the administrator removes the forbidden grant, the migration applies.
        await ExecuteCommittedAsync($"DELETE FROM identity.role_permissions WHERE role_id = '{SystemRoles.MarketingId}'");
        await MigrateAsync(null);

        Assert.Contains(EligibilityMigration, await ListAsync("SELECT migration_id FROM public.__ef_migrations_history"));
        Assert.Equal(["1"], await ListAsync("SELECT count(*)::text FROM identity.role_permissions"));
        await ExecuteCommittedAsync("DELETE FROM identity.role_permissions");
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

    /// <summary>Runs <paramref name="sql"/> and commits it (only for the migration test, which needs committed data).</summary>
    private async Task ExecuteCommittedAsync(string sql)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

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
