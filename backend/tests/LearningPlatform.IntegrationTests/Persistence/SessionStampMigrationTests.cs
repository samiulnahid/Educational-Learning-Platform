using System.Security.Cryptography;
using System.Text;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Persistence;

/// <summary>Own container: these tests roll the session-stamp migration back and forth.</summary>
public sealed class SessionStampMigrationApiFactory : ContainersApiFactory;

/// <summary>
/// Migration <c>Identity_SessionSecurityStamp</c> (approved decision D-1) against a disposable database
/// that already holds sessions from before the migration:
/// <list type="bullet">
/// <item>Up: every still-active session is revoked (<c>security_stamp_migration</c>) and gets the SHA-256
/// of its user's current stamp; sessions already revoked keep their time and reason; nothing else changes;
/// the column is NOT NULL with a 32-byte check.</item>
/// <item>Down: only the check constraint and the column are removed; revoked sessions stay revoked.</item>
/// </list>
/// </summary>
public sealed class SessionStampMigrationTests(SessionStampMigrationApiFactory factory) : IClassFixture<SessionStampMigrationApiFactory>
{
    private const string IdentityInitial = "20261105013537_Identity_Initial";
    private const string SessionStamp = "20261105062942_Identity_SessionSecurityStamp";
    private static readonly DateTimeOffset EarlierRevocation = new(2026, 11, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task UpThenDownThenUp_HandlesExistingSessionsAndTouchesNothingElse()
    {
        await MigrateAsync(IdentityInitial);
        Assert.False(await ColumnExistsAsync());

        var withStamp = await InsertUserAsync("STAMP-ONE");
        var otherUser = await InsertUserAsync("STAMP-TWO");
        var withoutStamp = await InsertUserAsync(stamp: null);
        var active = await InsertSessionAsync(withStamp, revokedAt: null, reason: null, expiresInDays: 14);
        var expired = await InsertSessionAsync(withStamp, revokedAt: null, reason: null, expiresInDays: -1);
        var alreadyRevoked = await InsertSessionAsync(otherUser, EarlierRevocation, "logout", expiresInDays: 14);
        var noStampUser = await InsertSessionAsync(withoutStamp, revokedAt: null, reason: null, expiresInDays: 14);
        var token = await InsertRefreshTokenAsync(active);
        var unchangedBefore = await SnapshotAsync();

        // ---- Up ----
        var beforeUp = DateTimeOffset.UtcNow.AddSeconds(-5);
        await MigrateAsync(SessionStamp);

        Assert.True(await ColumnIsNotNullAsync());
        Assert.True(await ConstraintExistsAsync());
        foreach (var (session, stamp) in new[] { (active, "STAMP-ONE"), (expired, "STAMP-ONE"), (noStampUser, "") })
        {
            var row = await SessionAsync(session);
            Assert.Equal("security_stamp_migration", row.Reason);
            Assert.True(row.RevokedAt >= beforeUp, "active sessions are revoked by the migration");
            Assert.Equal(Sha256(stamp), row.Hash);
        }

        var kept = await SessionAsync(alreadyRevoked);
        Assert.Equal(("logout", EarlierRevocation), (kept.Reason, kept.RevokedAt!.Value));
        Assert.Equal(Sha256("STAMP-TWO"), kept.Hash);
        Assert.Equal(unchangedBefore, await SnapshotAsync()); // every other column, users and refresh tokens unchanged
        Assert.True(await ExistsAsync($"SELECT 1 FROM identity.refresh_tokens WHERE id = '{token}' AND consumed_at IS NULL"));

        // ---- Down: only the constraint and the column go; nothing is un-revoked ----
        var revokedByUp = await SessionAsync(active);
        await MigrateAsync(IdentityInitial);

        Assert.False(await ColumnExistsAsync());
        Assert.False(await ConstraintExistsAsync());
        Assert.Equal(unchangedBefore, await SnapshotAsync());
        Assert.Equal((revokedByUp.Reason, revokedByUp.RevokedAt), await RevocationAsync(active));
        Assert.Equal(("logout", (DateTimeOffset?)EarlierRevocation), await RevocationAsync(alreadyRevoked));
        Assert.Equal(["4"], await ListAsync("SELECT count(*)::text FROM identity.roles"));
        Assert.True(await ExistsAsync("SELECT 1 FROM pg_trigger WHERE tgname = 'trg_audit_logs_append_only'"));
        Assert.True(await ExistsAsync("SELECT 1 FROM pg_constraint WHERE conname = 'ck_refresh_tokens_token_hash_length'"));
        Assert.DoesNotContain(SessionStamp, await ListAsync("SELECT migration_id FROM public.__ef_migrations_history"));

        // ---- Up again: works, and already-revoked sessions keep their reason ----
        await MigrateAsync(SessionStamp);

        Assert.True(await ColumnIsNotNullAsync());
        Assert.Equal(revokedByUp.Reason, (await SessionAsync(active)).Reason);
        Assert.Equal(Sha256("STAMP-ONE"), (await SessionAsync(active)).Hash);
    }

    [Theory]
    [InlineData(31)]
    [InlineData(33)]
    [InlineData(0)]
    public async Task Constraint_RejectsHashesThatAreNot32Bytes(int length)
    {
        await MigrateAsync(SessionStamp);
        var user = await InsertUserAsync("STAMP-C");

        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertSessionAsync(user, null, null, 14, hash: new byte[length]));

        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
    }

    [Fact]
    public async Task Column_RejectsNull()
    {
        await MigrateAsync(SessionStamp);
        var user = await InsertUserAsync("STAMP-N");

        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            ExecuteAsync(
                "INSERT INTO identity.sessions (id, user_id, created_at, last_seen_at, expires_at, mfa_verified, security_stamp_hash) " +
                $"VALUES ('{Guid.NewGuid()}', '{user}', now(), now(), now() + interval '1 day', false, NULL)"));

        Assert.Equal(PostgresErrorCodes.NotNullViolation, error.SqlState);
    }

    private async Task MigrateAsync(string target)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().GetService<IMigrator>().MigrateAsync(target);
    }

    private async Task<Guid> InsertUserAsync(string? stamp)
    {
        var id = Guid.NewGuid();
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO identity.users (id, full_name, role_id, status, created_at, is_deleted, email_confirmed,
                phone_number_confirmed, two_factor_enabled, lockout_enabled, access_failed_count, security_stamp, email, normalized_email)
            VALUES (@id, 'Migration Test', '00000000-0000-7000-8000-000000000002', 'Active', now(), false, true,
                false, false, true, 0, @stamp, @email, upper(@email))
            """,
            connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("stamp", (object?)stamp ?? DBNull.Value);
        command.Parameters.AddWithValue("email", $"mig-{id:N}@example.com");
        await command.ExecuteNonQueryAsync();
        return id;
    }

    private async Task<Guid> InsertSessionAsync(
        Guid userId,
        DateTimeOffset? revokedAt,
        string? reason,
        int expiresInDays,
        byte[]? hash = null)
    {
        var id = Guid.NewGuid();
        var withHash = hash is not null;
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            "INSERT INTO identity.sessions (id, user_id, created_at, last_seen_at, expires_at, revoked_at, revoked_reason, ip_address, user_agent, mfa_verified"
            + (withHash ? ", security_stamp_hash" : string.Empty) + ") "
            + "VALUES (@id, @user, @created, @created, @expires, @revoked, @reason, '203.0.113.9', 'MigrationTest/1.0', false"
            + (withHash ? ", @hash" : string.Empty) + ")",
            connection);
        var created = new DateTimeOffset(2026, 10, 20, 9, 30, 0, TimeSpan.Zero);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("user", userId);
        command.Parameters.AddWithValue("created", created);
        command.Parameters.AddWithValue("expires", DateTimeOffset.UtcNow.AddDays(expiresInDays));
        command.Parameters.AddWithValue("revoked", (object?)revokedAt ?? DBNull.Value);
        command.Parameters.AddWithValue("reason", (object?)reason ?? DBNull.Value);
        if (withHash)
        {
            command.Parameters.AddWithValue("hash", hash!);
        }

        await command.ExecuteNonQueryAsync();
        return id;
    }

    private async Task<Guid> InsertRefreshTokenAsync(Guid sessionId)
    {
        var id = Guid.NewGuid();
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            "INSERT INTO identity.refresh_tokens (id, session_id, token_hash, created_at, expires_at) VALUES (@id, @session, @hash, now(), now() + interval '14 days')",
            connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("session", sessionId);
        command.Parameters.AddWithValue("hash", RandomNumberGenerator.GetBytes(32));
        await command.ExecuteNonQueryAsync();
        return id;
    }

    /// <summary>Everything the migration must not change: other session columns, all users, all refresh tokens.</summary>
    private Task<List<string>> SnapshotAsync() => ListAsync(
        """
        SELECT 's|' || id || '|' || user_id || '|' || created_at || '|' || last_seen_at || '|' || expires_at || '|'
               || coalesce(ip_address, '') || '|' || coalesce(user_agent, '') || '|' || mfa_verified FROM identity.sessions
        UNION ALL
        SELECT 'u|' || id || '|' || coalesce(security_stamp, '<null>') || '|' || status || '|' || coalesce(concurrency_stamp, '<null>') FROM identity.users
        UNION ALL
        SELECT 'r|' || id || '|' || session_id || '|' || encode(token_hash, 'hex') || '|' || coalesce(consumed_at::text, '') FROM identity.refresh_tokens
        ORDER BY 1
        """);

    private async Task<(string? Reason, DateTimeOffset? RevokedAt, byte[] Hash)> SessionAsync(Guid id)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand("SELECT revoked_reason, revoked_at, security_stamp_hash FROM identity.sessions WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", id);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (
            reader.IsDBNull(0) ? null : reader.GetString(0),
            reader.IsDBNull(1) ? null : reader.GetFieldValue<DateTimeOffset>(1),
            reader.GetFieldValue<byte[]>(2));
    }

    private async Task<(string? Reason, DateTimeOffset? RevokedAt)> RevocationAsync(Guid id)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand("SELECT revoked_reason, revoked_at FROM identity.sessions WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", id);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (reader.IsDBNull(0) ? null : reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetFieldValue<DateTimeOffset>(1));
    }

    private Task<bool> ColumnExistsAsync() => ExistsAsync(
        "SELECT 1 FROM information_schema.columns WHERE table_schema = 'identity' AND table_name = 'sessions' AND column_name = 'security_stamp_hash'");

    private Task<bool> ColumnIsNotNullAsync() => ExistsAsync(
        "SELECT 1 FROM information_schema.columns WHERE table_schema = 'identity' AND table_name = 'sessions' AND column_name = 'security_stamp_hash' AND is_nullable = 'NO' AND data_type = 'bytea'");

    private Task<bool> ConstraintExistsAsync() => ExistsAsync(
        "SELECT 1 FROM pg_constraint WHERE conname = 'ck_sessions_security_stamp_hash_length' AND pg_get_constraintdef(oid) LIKE '%octet_length(security_stamp_hash) = 32%'");

    private static byte[] Sha256(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    private async Task<bool> ExistsAsync(string sql) => (await ListAsync(sql)).Count > 0;

    private async Task<List<string>> ListAsync(string sql)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        while (await reader.ReadAsync())
        {
            values.Add(reader.IsDBNull(0) ? "<null>" : reader.GetValue(0).ToString()!);
        }

        return values;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        return connection;
    }
}
