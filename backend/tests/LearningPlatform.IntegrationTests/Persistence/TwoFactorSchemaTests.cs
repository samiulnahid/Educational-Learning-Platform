using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Persistence;

/// <summary>Own container: these tests roll migration M2 back and forth.</summary>
public sealed class TwoFactorSchemaApiFactory : ContainersApiFactory;

/// <summary>
/// S2.5, migration M2 <c>Identity_TwoFactor</c>, against a disposable database only (never the owner's database). M2 is
/// additive: one nullable column on <c>identity.users</c> and two new tables. Down and Up keep every existing row; the
/// database itself enforces the challenge and recovery-code rules (direct SQL, every write rolled back).
/// </summary>
public sealed class TwoFactorSchemaTests(TwoFactorSchemaApiFactory factory) : IClassFixture<TwoFactorSchemaApiFactory>
{
    private const string RolePermissionsMigration = "20261111173147_Identity_RolePermissions";
    private static readonly string Hash = new('a', 64);   // 32 bytes as hex
    private static readonly string Short = new('a', 62);  // 31 bytes

    [Fact]
    public async Task Upgrade_FromM1_KeepsExistingRows_DownRemovesOnlyM2_AndUpAgainWorks()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var session = await TestSessions.PasswordOnlyAsync(factory, account.Id, SystemRoles.SuperAdmin);
        var before = await Scalar($"SELECT email || '|' || security_stamp || '|' || role_id FROM identity.users WHERE id = '{account.Id}'");

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var migrator = scope.ServiceProvider.GetRequiredService<AppDbContext>().GetService<IMigrator>();
            await migrator.MigrateAsync(RolePermissionsMigration);

            Assert.Equal("0", await Scalar("SELECT count(*) FROM information_schema.columns WHERE table_schema = 'identity' AND table_name = 'users' AND column_name = 'two_factor_last_time_step'"));
            Assert.Equal("f", await Scalar("SELECT (to_regclass('identity.two_factor_challenges') IS NOT NULL OR to_regclass('identity.recovery_codes') IS NOT NULL)::text::char"));
            Assert.Equal(before, await Scalar($"SELECT email || '|' || security_stamp || '|' || role_id FROM identity.users WHERE id = '{account.Id}'"));
            Assert.Equal("1", await Scalar($"SELECT count(*) FROM identity.sessions WHERE id = '{session.SessionId}' AND revoked_at IS NULL"));

            // Up through the latest migration (M2, then M3 Academic_Initial, which does not touch these rows).
            await migrator.MigrateAsync();
        }

        // Existing rows are untouched by Up: no data is rewritten, and the new column starts empty.
        Assert.Equal(before, await Scalar($"SELECT email || '|' || security_stamp || '|' || role_id FROM identity.users WHERE id = '{account.Id}'"));
        Assert.Equal("|f", await Scalar($"SELECT coalesce(two_factor_last_time_step::text, '') || '|' || two_factor_enabled::text::char FROM identity.users WHERE id = '{account.Id}'"));
        Assert.Equal("f|", await Scalar($"SELECT mfa_verified::text::char || '|' || coalesce(revoked_reason, '') FROM identity.sessions WHERE id = '{session.SessionId}'"));
        Assert.Equal("0|0", await Scalar("SELECT (SELECT count(*) FROM identity.two_factor_challenges) || '|' || (SELECT count(*) FROM identity.recovery_codes)"));
    }

    public static TheoryData<string, string> InvalidChallenges => new()
    {
        { "unknown purpose", Challenge(purpose: "'Login'") },
        { "short token hash", Challenge(tokenHash: $"decode('{Short}', 'hex')") },
        { "short stamp hash", Challenge(stampHash: $"decode('{Short}', 'hex')") },
        { "longer than five minutes", Challenge(expiresAt: "now() + interval '301 seconds'") },
        { "expired before created", Challenge(expiresAt: "now() - interval '1 second'") },
        { "pending secret on a verify challenge", Challenge(purpose: "'Verify'", pending: "'protected'") },
    };

    [Theory]
    [MemberData(nameof(InvalidChallenges))]
    public async Task InvalidChallengeRows_AreRejectedByTheDatabase(string name, string insert)
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteRolledBackAsync(insert.Replace("@user", account.Id.ToString(), StringComparison.Ordinal)));
        Assert.True(error.SqlState == PostgresErrorCodes.CheckViolation, name);
    }

    [Fact]
    public async Task ValidRows_AreAccepted_DuplicatesAndUnknownUsersAreNot()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var user = account.Id.ToString();

        await ExecuteRolledBackAsync(Challenge(pending: "'protected-payload'").Replace("@user", user, StringComparison.Ordinal), Challenge(purpose: "'Verify'", tokenHash: $"decode('{new string('b', 64)}', 'hex')").Replace("@user", user, StringComparison.Ordinal));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, (await Assert.ThrowsAsync<PostgresException>(() =>
            ExecuteRolledBackAsync(Challenge().Replace("@user", user, StringComparison.Ordinal), Challenge().Replace("@user", user, StringComparison.Ordinal)))).SqlState);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, (await Assert.ThrowsAsync<PostgresException>(() =>
            ExecuteRolledBackAsync(Challenge().Replace("@user", Guid.NewGuid().ToString(), StringComparison.Ordinal)))).SqlState);

        await ExecuteRolledBackAsync(RecoveryCode(user, Hash));
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(() => ExecuteRolledBackAsync(RecoveryCode(user, Short)))).SqlState);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, (await Assert.ThrowsAsync<PostgresException>(() => ExecuteRolledBackAsync(RecoveryCode(user, Hash), RecoveryCode(user, Hash)))).SqlState);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, (await Assert.ThrowsAsync<PostgresException>(() => ExecuteRolledBackAsync(RecoveryCode(Guid.NewGuid().ToString(), Hash)))).SqlState);
    }

    private static string Challenge(string purpose = "'Setup'", string? tokenHash = null, string? stampHash = null, string expiresAt = "now() + interval '300 seconds'", string pending = "NULL") =>
        "INSERT INTO identity.two_factor_challenges (id, user_id, purpose, token_hash, security_stamp_hash, pending_secret, created_at, expires_at) "
        + $"VALUES (gen_random_uuid(), '@user', {purpose}, {tokenHash ?? $"decode('{Hash}', 'hex')"}, {stampHash ?? $"decode('{Hash}', 'hex')"}, {pending}, now(), {expiresAt})";

    private static string RecoveryCode(string userId, string hexHash) =>
        $"INSERT INTO identity.recovery_codes (id, user_id, code_hash, created_at) VALUES (gen_random_uuid(), '{userId}', decode('{hexHash}', 'hex'), now())";

    private async Task ExecuteRolledBackAsync(params string[] statements)
    {
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        foreach (var sql in statements)
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            await command.ExecuteNonQueryAsync();
        }

        await transaction.RollbackAsync();
    }

    private async Task<string?> Scalar(string sql)
    {
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? null : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
    }
}
