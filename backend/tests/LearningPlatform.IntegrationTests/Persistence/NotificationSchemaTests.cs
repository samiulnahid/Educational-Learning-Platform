using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Persistence;

/// <summary>Own disposable database (Testcontainers) for the <c>notification</c> schema tests.</summary>
public sealed class NotificationSchemaApiFactory : ContainersApiFactory;

/// <summary>
/// G1 Email Outbox, S1 and S2: the database itself enforces the outbox rules (backend-architecture.md §8.1.2, §8.1.10),
/// whatever writes the rows. Raw SQL on a disposable database: every check constraint, the payload size limit, the
/// recipient foreign key (RESTRICT), the one-active-message rule (decision A), the claim id rule (M-3), the indexes and
/// the S2 migration's rollback and re-apply.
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
    [InlineData("claim_id", "gen_random_uuid()", "ck_outbox_messages_lease")]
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
        var claim = lease is null ? "NULL" : "gen_random_uuid()";

        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(Insert(
            user, ("status", $"'{status}'"), ("protected_payload", payload), ("lease_until", lease ?? "NULL"), ("claim_id", claim))));

        Assert.Equal("ck_outbox_messages_payload_by_status", error.ConstraintName);
    }

    [Fact]
    public async Task TheLifecycleStates_AcceptTheirApprovedPayloadAndLeaseCombinations()
    {
        var user = await NewUserAsync();

        await ExecuteAsync(Insert(user, ("status", "'Claimed'"), ("lease_until", "now() + interval '1 minute'"), ("claim_id", "gen_random_uuid()")));
        await ExecuteAsync(Insert(user, ("status", "'Sent'"), ("protected_payload", "NULL")));
        await ExecuteAsync(Insert(user, ("status", "'Cancelled'"), ("protected_payload", "NULL")));
        await ExecuteAsync(Insert(user, ("status", "'Expired'"), ("protected_payload", "NULL")));
        await ExecuteAsync(Insert(user, ("status", "'DeadLettered'"))); // keeps the payload while re-drive is possible
        await ExecuteAsync(Insert(user, ("status", "'DeadLettered'"), ("protected_payload", "NULL"))); // or purged

        Assert.Equal("6", _db.Single($"SELECT count(*) FROM notification.outbox_messages WHERE recipient_user_id = '{user}'"));
    }

    /// <summary>
    /// G1 S2 (M-3): a claim has a lease and a claim id, both or neither, and only while Claimed. Each half alone is
    /// refused.
    /// </summary>
    [Theory]
    [InlineData("now() + interval '1 minute'", "NULL")]
    [InlineData("NULL", "gen_random_uuid()")]
    [InlineData("NULL", "NULL")]
    public async Task AClaim_NeedsBothALeaseAndAClaimId(string lease, string claim)
    {
        var user = await NewUserAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(
            Insert(user, ("status", "'Claimed'"), ("lease_until", lease), ("claim_id", claim))));

        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        Assert.Equal("ck_outbox_messages_lease", error.ConstraintName);
    }

    /// <summary>
    /// Decision A: at most one active (Pending or Claimed) message per recipient and kind, whichever of the two each one
    /// is; DeadLettered and the purged states are outside the rule, and another kind is independent.
    /// </summary>
    [Theory]
    [InlineData("Pending", "Pending")]
    [InlineData("Pending", "Claimed")]
    [InlineData("Claimed", "Pending")]
    [InlineData("Claimed", "Claimed")]
    public async Task AtMostOneActiveMessagePerRecipientAndKind(string first, string second)
    {
        var user = await NewUserAsync();
        await ExecuteAsync(Insert(user, Active(first)));
        await ExecuteAsync(Insert(user, ("kind", "'Invitation'")));
        await ExecuteAsync(Insert(user, ("status", "'Cancelled'"), ("protected_payload", "NULL")));
        await ExecuteAsync(Insert(user, ("status", "'DeadLettered'")));
        await ExecuteAsync(Insert(user, ("status", "'Sent'"), ("protected_payload", "NULL")));

        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(Insert(user, Active(second))));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
        Assert.Equal("ux_outbox_messages_active_per_recipient_kind", error.ConstraintName);
    }

    [Fact]
    public async Task DeadLetteredAndPurgedMessages_NeverBlockANewActiveMessage()
    {
        var user = await NewUserAsync();
        await ExecuteAsync(Insert(user, ("status", "'DeadLettered'")));
        await ExecuteAsync(Insert(user, ("status", "'DeadLettered'")));
        await ExecuteAsync(Insert(user, ("status", "'Expired'"), ("protected_payload", "NULL")));

        await ExecuteAsync(Insert(user, Active("Claimed")));

        Assert.Equal("4", _db.Single($"SELECT count(*) FROM notification.outbox_messages WHERE recipient_user_id = '{user}'"));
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
            [
                "ix_outbox_messages_due", "ix_outbox_messages_expiry", "ix_outbox_messages_lease", "ix_outbox_messages_recipient_user_id",
                "pk_outbox_messages", "ux_outbox_messages_active_per_recipient_kind",
            ],
            indexes.Keys.ToArray());
        Assert.EndsWith("(next_attempt_at, id) WHERE ((status)::text = 'Pending'::text)", indexes["ix_outbox_messages_due"], StringComparison.Ordinal);
        Assert.EndsWith(
            "(expires_at) WHERE ((status)::text = ANY ((ARRAY['Pending'::character varying, 'Claimed'::character varying, 'DeadLettered'::character varying])::text[]))",
            indexes["ix_outbox_messages_expiry"], StringComparison.Ordinal);
        Assert.EndsWith("(lease_until) WHERE ((status)::text = 'Claimed'::text)", indexes["ix_outbox_messages_lease"], StringComparison.Ordinal);
        Assert.EndsWith("(recipient_user_id)", indexes["ix_outbox_messages_recipient_user_id"], StringComparison.Ordinal);
        Assert.StartsWith("CREATE UNIQUE INDEX", indexes["ux_outbox_messages_active_per_recipient_kind"], StringComparison.Ordinal);
        Assert.EndsWith(
            "(recipient_user_id, kind) WHERE ((status)::text = ANY ((ARRAY['Pending'::character varying, 'Claimed'::character varying])::text[]))",
            indexes["ux_outbox_messages_active_per_recipient_kind"], StringComparison.Ordinal);
        Assert.Equal("RESTRICT", _db.Single(
            "SELECT delete_rule FROM information_schema.referential_constraints WHERE constraint_name = 'fk_outbox_messages_users_recipient_user_id'"));
    }

    /// <summary>
    /// The S2 migration rolls back to the S1 schema without losing a row (a Claimed message is released to Pending, so
    /// nothing is stranded), restores the Pending-only index and the S1 lease rule, and re-applies cleanly: the stricter
    /// active index, the claim id rule and the new indexes come back. Leaves the database at the latest migration.
    /// </summary>
    [Fact]
    public async Task TheS2Migration_RollsBackWithoutLosingRows_AndReapplies()
    {
        var user = await NewUserAsync();
        var claimed = Guid.NewGuid();
        await ExecuteAsync(Insert(user, [("id", $"'{claimed}'"), ("attempts", "3"), .. Active("Claimed")]));
        await ExecuteAsync(Insert(user, ("kind", "'Invitation'")));
        await ExecuteAsync(Insert(user, ("status", "'DeadLettered'")));
        await ExecuteAsync(Insert(user, ("status", "'Sent'"), ("protected_payload", "NULL")));
        var before = _db.Rows(
            $"SELECT id::text, kind, protected_payload IS NOT NULL FROM notification.outbox_messages WHERE recipient_user_id = '{user}' ORDER BY id");

        try
        {
            await ContainersApiFactory.MigrateAsync(factory.PostgresConnectionString, "20261201013733_Notification_Initial");

            Assert.Equal(before.Select(Row), _db.Rows(
                $"SELECT id::text, kind, protected_payload IS NOT NULL FROM notification.outbox_messages WHERE recipient_user_id = '{user}' ORDER BY id").Select(Row));
            Assert.Equal("Pending|<null>|3", string.Join('|', Assert.Single(_db.Rows(
                $"SELECT status, coalesce(lease_until::text, '<null>'), attempts FROM notification.outbox_messages WHERE id = '{claimed}'"))));
            Assert.Equal("0", _db.Single(
                "SELECT count(*) FROM information_schema.columns WHERE table_schema = 'notification' AND table_name = 'outbox_messages' AND column_name = 'claim_id'"));
            Assert.Equal(
                ["ix_outbox_messages_due", "ix_outbox_messages_recipient_user_id", "pk_outbox_messages", "ux_outbox_messages_pending_per_recipient_kind"],
                _db.Column("SELECT indexname FROM pg_indexes WHERE schemaname = 'notification' AND tablename = 'outbox_messages' ORDER BY indexname"));
            var leaseRule = _db.Single("SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conname = 'ck_outbox_messages_lease'");
            Assert.Contains("(lease_until IS NOT NULL)", leaseRule, StringComparison.Ordinal);
            Assert.DoesNotContain("claim_id", leaseRule, StringComparison.Ordinal);

            // The S1 rule still holds after the rollback: one Pending message per recipient and kind.
            var duplicate = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(InsertS1(user)));
            Assert.Equal("ux_outbox_messages_pending_per_recipient_kind", duplicate.ConstraintName);
        }
        finally
        {
            await ContainersApiFactory.MigrateAsync(factory.PostgresConnectionString);
        }

        Assert.Equal(before.Select(Row), _db.Rows(
            $"SELECT id::text, kind, protected_payload IS NOT NULL FROM notification.outbox_messages WHERE recipient_user_id = '{user}' ORDER BY id").Select(Row));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM notification.outbox_messages WHERE recipient_user_id = '{user}' AND claim_id IS NOT NULL"));
        TheIndexes_MatchTheDesign();
        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(Insert(user, Active("Claimed"))));
        Assert.Equal("ux_outbox_messages_active_per_recipient_kind", error.ConstraintName);
        var noClaimId = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(
            Insert(user, ("kind", "'Invitation'"), ("status", "'DeadLettered'"), ("claim_id", "gen_random_uuid()"))));
        Assert.Equal("ck_outbox_messages_lease", noClaimId.ConstraintName);
    }

    // ---------------------------------------------------------------- helpers

    private static string Row(string[] row) => string.Join('|', row);

    /// <summary>The overrides that make a valid message of an active status (a claim has a lease and a claim id).</summary>
    private static (string Column, string Value)[] Active(string status) => status == "Claimed"
        ? [("status", "'Claimed'"), ("lease_until", "now() + interval '5 minutes'"), ("claim_id", "gen_random_uuid()")]
        : [("status", "'Pending'")];

    /// <summary>A valid Pending message in the S1 column set (no claim_id), for the rolled-back schema.</summary>
    private static string InsertS1(Guid user) =>
        "INSERT INTO notification.outbox_messages (id, kind, recipient_user_id, protected_payload, status, created_at, expires_at, " +
        $"status_changed_at, next_attempt_at, attempts, lease_until) VALUES ('{Guid.NewGuid()}', 'PasswordReset', '{user}', " +
        "decode('0102030405', 'hex'), 'Pending', now(), now() + interval '1 hour', now(), now(), 0, NULL)";

    private async Task<Guid> NewUserAsync() => (await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin)).UserId;

    /// <summary>An INSERT of a valid Pending message for <paramref name="user"/>, with <paramref name="overrides"/> applied.</summary>
    private static string Insert(Guid user, params IEnumerable<(string Column, string Value)> overrides)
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
            ["claim_id"] = "NULL",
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
