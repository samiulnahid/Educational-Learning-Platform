using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Persistence;

/// <summary>Own disposable database (Testcontainers) for the <c>notification</c> schema tests.</summary>
public sealed class NotificationSchemaApiFactory : ContainersApiFactory;

/// <summary>
/// G1 Email Outbox, S1: the database itself enforces the outbox rules (backend-architecture.md §8.1.2), whatever writes
/// the rows. Raw SQL on a disposable database: every check constraint, the payload size limit, the recipient foreign key
/// (RESTRICT), the one-pending-message rule and the indexes.
/// </summary>
public sealed class NotificationSchemaTests(NotificationSchemaApiFactory factory) : IClassFixture<NotificationSchemaApiFactory>
{
    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    [Fact]
    public async Task AValidPendingMessage_IsAccepted()
    {
        var user = await NewUserAsync();

        await ExecuteAsync(Insert(user));

        Assert.Equal("1", _db.Single($"SELECT count(*) FROM notification.outbox_messages WHERE recipient_user_id = '{user}'"));
    }

    [Theory]
    [InlineData("kind", "'EmailVerification'", "ck_outbox_messages_kind")]
    [InlineData("expires_at", "now() - interval '1 second'", "ck_outbox_messages_expiry")]
    [InlineData("status_changed_at", "now() - interval '1 second'", "ck_outbox_messages_status_changed_at")]
    [InlineData("next_attempt_at", "now() - interval '1 second'", "ck_outbox_messages_next_attempt_at")]
    [InlineData("attempts", "-1", "ck_outbox_messages_attempts")]
    [InlineData("protected_payload", "NULL", "ck_outbox_messages_payload_by_status")]
    [InlineData("protected_payload", "'\\x'::bytea", "ck_outbox_messages_payload_length")]
    [InlineData("protected_payload", "decode(repeat('ab', 513), 'hex')", "ck_outbox_messages_payload_length")]
    [InlineData("lease_until", "now() + interval '1 minute'", "ck_outbox_messages_lease")]
    public async Task ARowBreakingARule_IsRefusedByThatConstraint(string column, string value, string constraint)
    {
        var user = await NewUserAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(Insert(user, (column, value))));

        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        Assert.Equal(constraint, error.ConstraintName);
    }

    /// <summary>
    /// An unknown status also matches no payload rule, so the row breaks two constraints (PostgreSQL reports the first by
    /// name); the status constraint itself lists exactly the six approved states.
    /// </summary>
    [Fact]
    public async Task AnUnknownStatus_IsRefused_AndTheStatusRuleListsExactlyTheApprovedStates()
    {
        var user = await NewUserAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(Insert(user, ("status", "'Unknown'"))));

        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        Assert.Contains(error.ConstraintName, new[] { "ck_outbox_messages_status", "ck_outbox_messages_payload_by_status" });
        var definition = _db.Single("SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conname = 'ck_outbox_messages_status'");
        foreach (var state in new[] { "Pending", "Claimed", "Sent", "DeadLettered", "Cancelled", "Expired" })
        {
            Assert.Contains($"'{state}'", definition, StringComparison.Ordinal);
        }

        Assert.Equal(6, definition.Split("::character varying", StringSplitOptions.None).Length - 1);
    }

    [Fact]
    public async Task ThePayloadLimit_Accepts512Bytes_AndOneByte()
    {
        var user = await NewUserAsync();

        await ExecuteAsync(Insert(user, ("protected_payload", "decode(repeat('ab', 512), 'hex')")));
        await ExecuteAsync(Insert(user, ("kind", "'Invitation'"), ("protected_payload", "'\\x01'::bytea")));

        Assert.Equal("1|512", string.Join('|', _db.Column(
            $"SELECT octet_length(protected_payload) FROM notification.outbox_messages WHERE recipient_user_id = '{user}' ORDER BY 1")));
    }

    [Fact]
    public async Task NextAttemptAt_HasNoDefault_AndIsRequired()
    {
        var user = await NewUserAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(Insert(user, ("next_attempt_at", "NULL"))));

        Assert.Equal(PostgresErrorCodes.NotNullViolation, error.SqlState);
        Assert.Equal("0", _db.Single(
            "SELECT count(*) FROM information_schema.columns WHERE table_schema = 'notification' AND table_name = 'outbox_messages' AND column_default IS NOT NULL"));
    }

    [Theory]
    [InlineData("Sent", "decode('01', 'hex')", null)]
    [InlineData("Cancelled", "decode('01', 'hex')", null)]
    [InlineData("Expired", "decode('01', 'hex')", null)]
    [InlineData("Claimed", "NULL", "now() + interval '1 minute'")]
    public async Task PurgedStatesWithAPayload_OrAClaimWithoutOne_AreRefused(string status, string payload, string? lease)
    {
        var user = await NewUserAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(
            Insert(user, ("status", $"'{status}'"), ("protected_payload", payload), ("lease_until", lease ?? "NULL"))));

        Assert.Equal("ck_outbox_messages_payload_by_status", error.ConstraintName);
    }

    [Fact]
    public async Task TheLifecycleStates_AcceptTheirApprovedPayloadAndLeaseCombinations()
    {
        var user = await NewUserAsync();

        await ExecuteAsync(Insert(user, ("status", "'Claimed'"), ("lease_until", "now() + interval '1 minute'")));
        await ExecuteAsync(Insert(user, ("status", "'Sent'"), ("protected_payload", "NULL")));
        await ExecuteAsync(Insert(user, ("status", "'Cancelled'"), ("protected_payload", "NULL")));
        await ExecuteAsync(Insert(user, ("status", "'Expired'"), ("protected_payload", "NULL")));
        await ExecuteAsync(Insert(user, ("status", "'DeadLettered'"))); // keeps the payload while re-drive is possible
        await ExecuteAsync(Insert(user, ("status", "'DeadLettered'"), ("protected_payload", "NULL"))); // or purged

        Assert.Equal("6", _db.Single($"SELECT count(*) FROM notification.outbox_messages WHERE recipient_user_id = '{user}'"));
    }

    [Fact]
    public async Task AtMostOnePendingMessagePerRecipientAndKind_OtherStatesAndKindsAreUnaffected()
    {
        var user = await NewUserAsync();
        await ExecuteAsync(Insert(user));
        await ExecuteAsync(Insert(user, ("kind", "'Invitation'")));
        await ExecuteAsync(Insert(user, ("status", "'Cancelled'"), ("protected_payload", "NULL")));

        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(Insert(user)));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
        Assert.Equal("ux_outbox_messages_pending_per_recipient_kind", error.ConstraintName);
    }

    [Fact]
    public async Task TheRecipient_MustBeAUser_AndCannotBeDeletedWhileReferenced()
    {
        var missing = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(Insert(Guid.NewGuid())));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, missing.SqlState);
        Assert.Equal("fk_outbox_messages_users_recipient_user_id", missing.ConstraintName);

        var user = await NewUserAsync();
        await ExecuteAsync(Insert(user, ("status", "'Sent'"), ("protected_payload", "NULL")));
        var restricted = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(
            $"DELETE FROM identity.sessions WHERE user_id = '{user}'; DELETE FROM identity.users WHERE id = '{user}'"));
        Assert.Equal(PostgresErrorCodes.RestrictViolation, restricted.SqlState); // ON DELETE RESTRICT, not just NO ACTION
        Assert.Equal("fk_outbox_messages_users_recipient_user_id", restricted.ConstraintName);
    }

    [Fact]
    public void TheIndexes_MatchTheDesign()
    {
        var indexes = _db.Rows(
            "SELECT indexname, indexdef FROM pg_indexes WHERE schemaname = 'notification' AND tablename = 'outbox_messages' ORDER BY indexname")
            .ToDictionary(row => row[0], row => row[1]);

        Assert.Equal(
            ["ix_outbox_messages_due", "ix_outbox_messages_recipient_user_id", "pk_outbox_messages", "ux_outbox_messages_pending_per_recipient_kind"],
            indexes.Keys.ToArray());
        Assert.EndsWith("(next_attempt_at, id) WHERE ((status)::text = 'Pending'::text)", indexes["ix_outbox_messages_due"], StringComparison.Ordinal);
        Assert.EndsWith("(recipient_user_id)", indexes["ix_outbox_messages_recipient_user_id"], StringComparison.Ordinal);
        Assert.StartsWith("CREATE UNIQUE INDEX", indexes["ux_outbox_messages_pending_per_recipient_kind"], StringComparison.Ordinal);
        Assert.EndsWith("(recipient_user_id, kind) WHERE ((status)::text = 'Pending'::text)", indexes["ux_outbox_messages_pending_per_recipient_kind"], StringComparison.Ordinal);
        Assert.Equal("RESTRICT", _db.Single(
            "SELECT delete_rule FROM information_schema.referential_constraints WHERE constraint_name = 'fk_outbox_messages_users_recipient_user_id'"));
    }

    // ---------------------------------------------------------------- helpers

    private async Task<Guid> NewUserAsync() => (await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin)).UserId;

    /// <summary>An INSERT of a valid Pending message for <paramref name="user"/>, with <paramref name="overrides"/> applied.</summary>
    private static string Insert(Guid user, params (string Column, string Value)[] overrides)
    {
        var values = new Dictionary<string, string>
        {
            ["id"] = $"'{Guid.NewGuid()}'",
            ["kind"] = "'PasswordReset'",
            ["recipient_user_id"] = $"'{user}'",
            ["protected_payload"] = "decode('0102030405', 'hex')",
            ["status"] = "'Pending'",
            ["created_at"] = "now()",
            ["expires_at"] = "now() + interval '1 hour'",
            ["status_changed_at"] = "now()",
            ["next_attempt_at"] = "now()",
            ["attempts"] = "0",
            ["lease_until"] = "NULL",
        };
        foreach (var (column, value) in overrides)
        {
            values[column] = value;
        }

        return $"INSERT INTO notification.outbox_messages ({string.Join(", ", values.Keys)}) VALUES ({string.Join(", ", values.Values)})";
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
