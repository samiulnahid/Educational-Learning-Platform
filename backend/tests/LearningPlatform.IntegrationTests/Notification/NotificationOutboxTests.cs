using System.Buffers.Binary;
using System.Buffers.Text;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Notification;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Domain.Notification;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using LearningPlatform.IntegrationTests.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace LearningPlatform.IntegrationTests.Notification;

/// <summary>
/// G1 Email Outbox, S1: an own disposable database (Testcontainers), the adjustable clock of <see cref="AuthApiFactory"/>
/// and a counter of every database command the application sends (readers, non-queries and scalars).
/// </summary>
public sealed class NotificationApiFactory : AuthApiFactory
{
    public AllCommandsCounter AllCommands { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<LearningPlatform.Infrastructure.Persistence.AppDbContext>(options => options.AddInterceptors(AllCommands)));
    }
}

/// <summary>Records the text of every command, of every kind, that reaches the database.</summary>
public sealed class AllCommandsCounter : DbCommandInterceptor
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _commands = new();

    public IReadOnlyCollection<string> Commands => _commands.ToArray();

    public void Reset() => _commands.Clear();

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        _commands.Enqueue(command.CommandText);
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        _commands.Enqueue(command.CommandText);
        return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        _commands.Enqueue(command.CommandText);
        return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
    }
}

/// <summary>
/// G1 Email Outbox, S1 (backend-architecture.md §8.1): the transactional enqueue (same transaction, fail closed outside
/// one, the user-row lock and supersession of the earlier pending email) and the purpose-bound token payload envelope
/// (exact layout, RFC 9562 big-endian recipient, fail-closed opening, expiry, measured size). No email flow uses the
/// outbox yet, and no real email is sent.
/// </summary>
public sealed class NotificationOutboxTests(NotificationApiFactory factory, ITestOutputHelper output)
    : IClassFixture<NotificationApiFactory>, IDisposable
{
    /// <summary>The stable, versioned purpose (G1-9); pinned here so a silent change would fail this test.</summary>
    private const string Purpose = "LearningPlatform.Notification.AccountTokenPayload.v1";

    private readonly TestDatabase _db = new(factory.PostgresConnectionString);
    private readonly IServiceScope _scope = factory.Services.CreateScope();

    public void Dispose()
    {
        factory.Clock.Reset();
        _scope.Dispose();
    }

    // ---------------------------------------------------------------- enqueue

    [Fact]
    public async Task Enqueue_InsideATransaction_StoresOnePendingMessage_WithOnlyTheProtectedToken()
    {
        var user = await NewUserAsync();
        var token = NewToken();
        // Whole seconds: PostgreSQL keeps microseconds, .NET ticks are 100 ns.
        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(factory.Clock.GetUtcNow().ToUnixTimeSeconds()).AddMinutes(60);

        await EnqueueAsync(new AccountTokenEmail(OutboxMessageKind.PasswordReset, user, token, expiresAt));

        var row = Assert.Single(_db.Rows(
            "SELECT kind, status, attempts, coalesce(lease_until::text, '-'), (next_attempt_at = created_at AND status_changed_at = created_at)::text, " +
            $"expires_at::text, encode(protected_payload, 'hex') FROM notification.outbox_messages WHERE recipient_user_id = '{user}'"));
        Assert.Equal(("PasswordReset", "Pending", "0", "-", "true"), (row[0], row[1], row[2], row[3], row[4]));
        Assert.Equal(expiresAt, _db.Instant($"SELECT expires_at FROM notification.outbox_messages WHERE recipient_user_id = '{user}'"));

        // Only ciphertext at rest: not the token's text, its bytes, or any base64 form of them.
        var payload = Convert.FromHexString(row[6]);
        var tokenBytes = Base64Url.DecodeFromChars(token);
        Assert.False(Contains(payload, Encoding.ASCII.GetBytes(token)));
        Assert.False(Contains(payload, tokenBytes));
        Assert.False(Contains(payload, Encoding.ASCII.GetBytes(Convert.ToBase64String(tokenBytes))));
        Assert.DoesNotContain(token, Encoding.Latin1.GetString(payload), StringComparison.Ordinal);

        // The measured size (G1 S1 decision): far below the 512-byte limit; above 256 would be an early warning.
        output.WriteLine($"Protected payload: {payload.Length} bytes");
        Assert.InRange(payload.Length, 1, 256);

        // And it opens to exactly the token for this recipient and kind.
        var opened = Assert.IsType<TokenPayloadResult.Valid>(Protector().Unprotect(OutboxMessageKind.PasswordReset, user, payload));
        Assert.Equal(token, opened.Token);
    }

    [Fact]
    public async Task Enqueue_WhenTheTransactionRollsBack_LeavesNoMessage()
    {
        var user = await NewUserAsync();

        await using var scope = factory.Services.CreateAsyncScope();
        var outbox = scope.ServiceProvider.GetRequiredService<INotificationOutbox>();
        await Assert.ThrowsAsync<RolledBack>(() => scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(async ct =>
        {
            await outbox.EnqueueAccountTokenEmailAsync(Email(OutboxMessageKind.Invitation, user), ct);
            throw new RolledBack();
        }));

        Assert.Equal("0", _db.Single($"SELECT count(*) FROM notification.outbox_messages WHERE recipient_user_id = '{user}'"));
    }

    [Fact]
    public async Task Enqueue_OutsideATransaction_Throws_BeforeAnySqlIsSent_AndStoresNothing()
    {
        var user = await NewUserAsync();
        var token = NewToken();

        await using var scope = factory.Services.CreateAsyncScope();
        var outbox = scope.ServiceProvider.GetRequiredService<INotificationOutbox>();
        factory.AllCommands.Reset();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            outbox.EnqueueAccountTokenEmailAsync(new AccountTokenEmail(OutboxMessageKind.PasswordReset, user, token, factory.Clock.GetUtcNow().AddHours(1))));

        Assert.Contains("must run inside ITransactionRunner", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(token, error.ToString(), StringComparison.Ordinal);
        Assert.Empty(factory.AllCommands.Commands); // deterministic: not a single command reached the database
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM notification.outbox_messages WHERE recipient_user_id = '{user}'"));
    }

    [Fact]
    public async Task Enqueue_ForAnUnknownRecipient_Throws_AndStoresNothing()
    {
        var unknown = Guid.NewGuid();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => EnqueueAsync(Email(OutboxMessageKind.PasswordReset, unknown)));

        Assert.Contains("existing account", error.Message, StringComparison.Ordinal);
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM notification.outbox_messages WHERE recipient_user_id = '{unknown}'"));
    }

    [Fact]
    public async Task Enqueue_ASecondTimeForTheSameRecipientAndKind_CancelsAndPurgesTheEarlierPendingMessage()
    {
        var user = await NewUserAsync();
        await EnqueueAsync(Email(OutboxMessageKind.PasswordReset, user));
        await EnqueueAsync(Email(OutboxMessageKind.Invitation, user)); // another kind: unaffected
        var first = _db.Single($"SELECT id FROM notification.outbox_messages WHERE recipient_user_id = '{user}' AND kind = 'PasswordReset'");
        factory.Clock.Advance(TimeSpan.FromMinutes(1));

        await EnqueueAsync(Email(OutboxMessageKind.PasswordReset, user));

        Assert.Equal("Cancelled|true|true", _db.Single(
            "SELECT status || '|' || (protected_payload IS NULL)::text || '|' || (status_changed_at > created_at)::text " +
            $"FROM notification.outbox_messages WHERE id = '{first}'"));
        Assert.Equal("PasswordReset:Pending|Invitation:Pending", string.Join('|', _db.Column(
            "SELECT kind || ':' || status FROM notification.outbox_messages " +
            $"WHERE recipient_user_id = '{user}' AND status = 'Pending' ORDER BY kind DESC")));
    }

    /// <summary>
    /// G1 S2, decision A: a newer enqueue also cancels a Claimed message of the same recipient and kind (a dispatcher may
    /// be sending it), purging its payload and clearing its lease and claim id, so the dispatcher's every later fenced
    /// statement matches nothing. A DeadLettered message keeps its payload (S1 behaviour unchanged) and another kind is
    /// untouched.
    /// </summary>
    [Fact]
    public async Task Enqueue_CancelsAClaimedMessageOfTheSameKind_ButLeavesDeadLetteredOnesAndOtherKinds()
    {
        var user = await NewUserAsync();
        var claimed = InsertRaw(user, OutboxMessageKind.PasswordReset, "Claimed", attempts: 1);
        var deadLettered = InsertRaw(user, OutboxMessageKind.PasswordReset, "DeadLettered", attempts: 2);
        var otherKind = InsertRaw(user, OutboxMessageKind.Invitation, "Claimed", attempts: 1);

        await EnqueueAsync(Email(OutboxMessageKind.PasswordReset, user));

        Assert.Equal("Cancelled|true|<null>|<null>|1", RowState(claimed));
        Assert.Equal("DeadLettered|false|<null>|<null>|2", RowState(deadLettered));
        Assert.Equal("Claimed|false|set|set|1", RowState(otherKind));
        Assert.Equal("1", _db.Single(
            $"SELECT count(*) FROM notification.outbox_messages WHERE recipient_user_id = '{user}' AND kind = 'PasswordReset' AND status = 'Pending'"));
        AssertTimestampRulesHold(user, expectedRows: 4);
    }

    /// <summary>
    /// The previous assessment's F-0: a Pending message the dispatcher holds (a key hold, due later) or one at the attempt
    /// limit never blocks a new token's email: the enqueue cancels and purges it (its token was just superseded).
    /// </summary>
    [Theory]
    [InlineData(0, 30)]
    [InlineData(8, 0)]
    public async Task Enqueue_SupersedesAHeldOrExhaustedPendingMessage(int attempts, int dueInMinutes)
    {
        var user = await NewUserAsync();
        var held = InsertRaw(user, OutboxMessageKind.Invitation, "Pending", attempts, nextAttemptInMinutes: dueInMinutes);

        await EnqueueAsync(Email(OutboxMessageKind.Invitation, user));

        Assert.Equal($"Cancelled|true|<null>|<null>|{attempts}", RowState(held));
        Assert.Equal("1", _db.Single(
            $"SELECT count(*) FROM notification.outbox_messages WHERE recipient_user_id = '{user}' AND status = 'Pending'"));
    }

    [Fact]
    public async Task Enqueue_ConcurrentlyForTheSameRecipientAndKind_IsSerializedByTheUserLock_AndTheNewestWins()
    {
        var user = await NewUserAsync();
        var holdA = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var aEnqueued = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // A enqueues and keeps its transaction (and the user-row lock) open.
        var a = Task.Run(async () =>
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var outbox = scope.ServiceProvider.GetRequiredService<INotificationOutbox>();
            await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(async ct =>
            {
                await outbox.EnqueueAccountTokenEmailAsync(Email(OutboxMessageKind.PasswordReset, user), ct);
                aEnqueued.SetResult();
                await holdA.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
            });
        });
        await aEnqueued.Task.WaitAsync(TimeSpan.FromSeconds(30));

        // B must wait on the user-row lock (observed in pg_stat_activity, not by timing).
        var b = EnqueueAsync(Email(OutboxMessageKind.PasswordReset, user));
        await new AcademicTestClient(factory, factory.PostgresConnectionString).WaitForLockWaiterAsync("identity.users", TimeSpan.FromSeconds(20));
        Assert.False(b.IsCompleted);
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM notification.outbox_messages WHERE recipient_user_id = '{user}'"));

        holdA.SetResult();
        await a.WaitAsync(TimeSpan.FromSeconds(30));
        await b.WaitAsync(TimeSpan.FromSeconds(30));

        // Neither failed; A's message was superseded by B's (cancelled and purged), exactly one is pending.
        Assert.Equal("Cancelled:true|Pending:false", string.Join('|', _db.Column(
            "SELECT status || ':' || (protected_payload IS NULL)::text FROM notification.outbox_messages " +
            $"WHERE recipient_user_id = '{user}' ORDER BY created_at, status")));
    }

    /// <summary>
    /// Review M1: an enqueue that waits for the recipient's row lock reads the time only once it holds the lock. A raw
    /// connection holds the lock; B starts with the clock frozen at T0 and waits (observed in <c>pg_stat_activity</c>,
    /// not by timing); the clock moves to T1 and the holder commits a newer Pending message stamped T1 (the lock holder
    /// inserts it, as a concurrent enqueue would), which releases the lock. B must succeed, use T1 (not T0) and cancel
    /// and purge that message without breaking any timestamp rule.
    /// </summary>
    [Fact]
    public async Task Enqueue_ThatWaitedForTheLock_UsesTheTimeAfterTheWait_AndCancelsTheNewerMessageCommittedMeanwhile()
    {
        var user = await NewUserAsync();
        var t0 = TestTimeProvider.WholeSecondNow();
        var t1 = t0.AddMinutes(5);
        factory.Clock.FreezeAt(t0);

        await using var holder = await LockUserRowAsync(user);
        var b = EnqueueAsync(new AccountTokenEmail(OutboxMessageKind.PasswordReset, user, NewToken(), t0.AddHours(2)));
        await new AcademicTestClient(factory, factory.PostgresConnectionString).WaitForLockWaiterAsync("identity.users", TimeSpan.FromSeconds(20));
        Assert.False(b.IsCompleted);

        factory.Clock.Advance(t1 - t0);
        var newer = await InsertPendingAndCommitAsync(holder, user, createdAt: t1);
        await b.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal("Cancelled|true", _db.Single(
            $"SELECT status || '|' || (protected_payload IS NULL)::text FROM notification.outbox_messages WHERE id = '{newer}'"));
        Assert.Equal(t1, _db.Instant($"SELECT status_changed_at FROM notification.outbox_messages WHERE id = '{newer}'"));
        Assert.Equal(t1, _db.Instant(
            $"SELECT created_at FROM notification.outbox_messages WHERE recipient_user_id = '{user}' AND status = 'Pending'"));
        AssertTimestampRulesHold(user, expectedRows: 2);
    }

    /// <summary>
    /// Review M1, clock skew: the pending message was written by an instance whose clock is ahead (created after this
    /// request's "now"). Cancelling it stamps <c>status_changed_at</c> no earlier than its own <c>created_at</c>, so the
    /// constraint holds and the enqueue succeeds.
    /// </summary>
    [Fact]
    public async Task Enqueue_CancellingAMessageFromAClockThatIsAhead_NeverStampsTheChangeBeforeItsCreation()
    {
        var user = await NewUserAsync();
        var now = TestTimeProvider.WholeSecondNow();
        var ahead = now.AddMinutes(10);
        factory.Clock.FreezeAt(now);
        await using (var writer = await LockUserRowAsync(user))
        {
            await InsertPendingAndCommitAsync(writer, user, createdAt: ahead);
        }

        await EnqueueAsync(new AccountTokenEmail(OutboxMessageKind.PasswordReset, user, NewToken(), now.AddHours(1)));

        Assert.Equal("Cancelled|true|true", _db.Single(
            "SELECT status || '|' || (protected_payload IS NULL)::text || '|' || (status_changed_at = created_at)::text " +
            $"FROM notification.outbox_messages WHERE recipient_user_id = '{user}' AND created_at = '{ahead:O}'"));
        Assert.Equal(now, _db.Instant(
            $"SELECT created_at FROM notification.outbox_messages WHERE recipient_user_id = '{user}' AND status = 'Pending'"));
        AssertTimestampRulesHold(user, expectedRows: 2);
    }

    // ---------------------------------------------------------------- the payload envelope

    /// <summary>Review Option B: the token format the protector checks is Identity's own implementation, from DI.</summary>
    [Fact]
    public void TheAccountTokenFormat_IsIdentitysImplementation_RegisteredInTheCompositionRoot()
    {
        var format = factory.Services.GetRequiredService<LearningPlatform.Application.Identity.AccountTokens.IAccountTokenFormat>();

        Assert.Equal("LearningPlatform.Infrastructure.Identity.AccountTokens.AccountTokenFormat", format.GetType().FullName);
        Assert.True(format.IsWellFormed(NewToken()));
        Assert.False(format.IsWellFormed(NewToken()[..42]));
    }

    [Fact]
    public void Envelope_HasTheExactVersion1Layout_WithTheRecipientInRfc9562BigEndianOrder()
    {
        var recipient = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff");
        var token = NewToken();
        var notAfter = factory.Clock.GetUtcNow().AddMinutes(30);

        var payload = Protector().Protect(OutboxMessageKind.Invitation, recipient, token, notAfter);
        var envelope = RawProtector(OutboxMessageKind.Invitation).Unprotect(payload);

        Assert.Equal(68, envelope.Length);
        Assert.Equal(1, envelope[0]);
        Assert.Equal(notAfter.UtcTicks, BinaryPrimitives.ReadInt64BigEndian(envelope.AsSpan(1, 8)));
        Assert.Equal(Convert.FromHexString("00112233445566778899AABBCCDDEEFF"), envelope.AsSpan(9, 16).ToArray());
        Assert.Equal(token, Encoding.ASCII.GetString(envelope, 25, 43));
    }

    [Fact]
    public void Envelope_AnotherKind_AnotherRecipient_AnotherPurpose_OrTampering_IsInvalid_ButGarbageIsNever()
    {
        var recipient = Guid.NewGuid();
        var payload = Protector().Protect(OutboxMessageKind.PasswordReset, recipient, NewToken(), factory.Clock.GetUtcNow().AddMinutes(30));
        var tampered = (byte[])payload.Clone();
        tampered[^1] ^= 0x01;
        var otherPurpose = factory.Services.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("LearningPlatform.Identity.TwoFactor.TotpSecret.v1").Protect(Envelope(1, recipient, NewToken(), factory.Clock.GetUtcNow().AddMinutes(30)));

        Assert.Same(TokenPayloadResult.Invalid, Protector().Unprotect(OutboxMessageKind.Invitation, recipient, payload));
        Assert.Same(TokenPayloadResult.Invalid, Protector().Unprotect(OutboxMessageKind.PasswordReset, Guid.NewGuid(), payload));
        Assert.Same(TokenPayloadResult.Invalid, Protector().Unprotect(OutboxMessageKind.PasswordReset, recipient, otherPurpose));
        Assert.Same(TokenPayloadResult.Invalid, Protector().Unprotect(OutboxMessageKind.PasswordReset, recipient, tampered));
        // L1: bytes without a recognisable Data Protection header cannot be tied to a key, so they are never called
        // tampered (Invalid); they are KeyUnavailable and, like every decryption failure, never purged early (D1).
        Assert.Same(TokenPayloadResult.KeyUnavailable, Protector().Unprotect(OutboxMessageKind.PasswordReset, recipient, RandomNumberGenerator.GetBytes(160)));
        Assert.Same(TokenPayloadResult.Invalid, Protector().Unprotect(OutboxMessageKind.PasswordReset, recipient, []));
        Assert.Same(TokenPayloadResult.Invalid, Protector().Unprotect(OutboxMessageKind.PasswordReset, Guid.Empty, payload));
    }

    [Fact]
    public void Envelope_CorrectlyEncrypted_ButUnsupportedMalformedOrMixedEndian_IsInvalid()
    {
        var recipient = Guid.NewGuid();
        var notAfter = factory.Clock.GetUtcNow().AddMinutes(30);
        var token = NewToken();
        var raw = RawProtector(OutboxMessageKind.PasswordReset);
        TokenPayloadResult Open(byte[] envelope) => Protector().Unprotect(OutboxMessageKind.PasswordReset, recipient, raw.Protect(envelope));

        Assert.IsType<TokenPayloadResult.Valid>(Open(Envelope(1, recipient, token, notAfter))); // the control
        Assert.Same(TokenPayloadResult.Invalid, Open(Envelope(2, recipient, token, notAfter))); // unsupported version
        Assert.Same(TokenPayloadResult.Invalid, Open(Envelope(0, recipient, token, notAfter)));
        Assert.Same(TokenPayloadResult.Invalid, Open(Envelope(1, recipient, token, notAfter)[..67])); // too short
        Assert.Same(TokenPayloadResult.Invalid, Open([.. Envelope(1, recipient, token, notAfter), 0])); // too long

        var badToken = Envelope(1, recipient, token, notAfter);
        badToken[40] = (byte)'!';
        Assert.Same(TokenPayloadResult.Invalid, Open(badToken));

        var badTicks = Envelope(1, recipient, token, notAfter);
        BinaryPrimitives.WriteInt64BigEndian(badTicks.AsSpan(1, 8), long.MaxValue);
        Assert.Same(TokenPayloadResult.Invalid, Open(badTicks));

        // .NET's mixed-endian Guid layout (ToByteArray) is not the envelope's encoding.
        var mixedEndian = Envelope(1, recipient, token, notAfter);
        recipient.ToByteArray().CopyTo(mixedEndian, 9);
        Assert.Same(TokenPayloadResult.Invalid, Open(mixedEndian));
    }

    [Fact]
    public void Envelope_PastItsExpiry_IsExpired()
    {
        var recipient = Guid.NewGuid();
        var payload = Protector().Protect(OutboxMessageKind.Invitation, recipient, NewToken(), factory.Clock.GetUtcNow().AddMinutes(10));
        Assert.IsType<TokenPayloadResult.Valid>(Protector().Unprotect(OutboxMessageKind.Invitation, recipient, payload));

        factory.Clock.Advance(TimeSpan.FromMinutes(10));

        Assert.Same(TokenPayloadResult.Expired, Protector().Unprotect(OutboxMessageKind.Invitation, recipient, payload));
        var raw = RawProtector(OutboxMessageKind.Invitation).Protect(Envelope(1, recipient, NewToken(), factory.Clock.GetUtcNow().AddTicks(-1)));
        Assert.Same(TokenPayloadResult.Expired, Protector().Unprotect(OutboxMessageKind.Invitation, recipient, raw));
    }

    [Fact]
    public void Protect_RefusesAMalformedToken_AnEmptyRecipient_OrAPastExpiry_WithoutEchoingTheToken()
    {
        var now = factory.Clock.GetUtcNow();
        var token = NewToken();

        foreach (var malformed in new[] { token[..42], token + "A", "!" + token[1..], string.Empty })
        {
            var error = Assert.Throws<ArgumentException>(() => Protector().Protect(OutboxMessageKind.PasswordReset, Guid.NewGuid(), malformed, now.AddMinutes(5)));
            Assert.DoesNotContain(malformed.Length > 0 ? malformed : "\0", error.ToString(), StringComparison.Ordinal);
        }

        Assert.Throws<ArgumentException>(() => Protector().Protect(OutboxMessageKind.PasswordReset, Guid.Empty, token, now.AddMinutes(5)));
        var past = Assert.Throws<ArgumentException>(() => Protector().Protect(OutboxMessageKind.PasswordReset, Guid.NewGuid(), token, now));
        Assert.DoesNotContain(token, past.ToString(), StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- helpers

    private IAccountTokenPayloadProtector Protector() => _scope.ServiceProvider.GetRequiredService<IAccountTokenPayloadProtector>();

    private IDataProtector RawProtector(OutboxMessageKind kind) =>
        factory.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose, kind.ToString());

    private async Task<Guid> NewUserAsync() => (await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin)).UserId;

    private AccountTokenEmail Email(OutboxMessageKind kind, Guid user) => new(kind, user, NewToken(), factory.Clock.GetUtcNow().AddHours(1));

    private async Task EnqueueAsync(AccountTokenEmail email)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var outbox = scope.ServiceProvider.GetRequiredService<INotificationOutbox>();
        await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(ct => outbox.EnqueueAccountTokenEmailAsync(email, ct));
    }

    /// <summary>
    /// Inserts a message directly (a valid row of <paramref name="status"/>, created a minute ago; a Claimed one gets a
    /// lease and a claim id) and returns its id.
    /// </summary>
    private Guid InsertRaw(Guid user, OutboxMessageKind kind, string status, int attempts, int nextAttemptInMinutes = 0)
    {
        var id = Guid.NewGuid();
        var (lease, claim) = status == "Claimed" ? ("now() + interval '5 minutes'", "gen_random_uuid()") : ("NULL", "NULL");
        _db.Execute(
            "INSERT INTO notification.outbox_messages (id, kind, recipient_user_id, protected_payload, status, created_at, expires_at, " +
            "status_changed_at, next_attempt_at, attempts, lease_until, claim_id) " +
            $"VALUES ('{id}', '{kind}', '{user}', decode('0102030405', 'hex'), '{status}', now() - interval '1 minute', now() + interval '1 hour', " +
            $"now() - interval '1 minute', now() + interval '{nextAttemptInMinutes} minutes', {attempts}, {lease}, {claim})");
        return id;
    }

    /// <summary>status | payload purged | lease | claim id | attempts.</summary>
    private string RowState(Guid id) => string.Join('|', Assert.Single(_db.Rows(
        "SELECT status, (protected_payload IS NULL)::text, CASE WHEN lease_until IS NULL THEN '<null>' ELSE 'set' END, " +
        $"CASE WHEN claim_id IS NULL THEN '<null>' ELSE 'set' END, attempts FROM notification.outbox_messages WHERE id = '{id}'")));

    /// <summary>A raw connection (outside the application) that opens a transaction and holds the user's row lock.</summary>
    private async Task<UserRowLockHolder> LockUserRowAsync(Guid user)
    {
        var connection = new Npgsql.NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        var transaction = await connection.BeginTransactionAsync();
        await using var command = new Npgsql.NpgsqlCommand("SELECT id FROM identity.users WHERE id = @id FOR UPDATE", connection, transaction);
        command.Parameters.AddWithValue("id", user);
        Assert.Equal(user, (Guid)(await command.ExecuteScalarAsync())!);
        return new UserRowLockHolder(connection, transaction);
    }

    /// <summary>
    /// The lock holder inserts a valid Pending message stamped <paramref name="createdAt"/> and commits, which releases
    /// the row lock. Returns the message id.
    /// </summary>
    private static async Task<Guid> InsertPendingAndCommitAsync(UserRowLockHolder holder, Guid user, DateTimeOffset createdAt)
    {
        var id = Guid.NewGuid();
        await using var command = new Npgsql.NpgsqlCommand(
            """
            INSERT INTO notification.outbox_messages
                (id, kind, recipient_user_id, protected_payload, status, created_at, expires_at, status_changed_at,
                 next_attempt_at, attempts, lease_until)
            VALUES (@id, 'PasswordReset', @user, decode('0102030405', 'hex'), 'Pending', @created, @expires, @created, @created, 0, NULL)
            """, holder.Connection, holder.Transaction);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("user", user);
        command.Parameters.AddWithValue("created", createdAt);
        command.Parameters.AddWithValue("expires", createdAt.AddHours(1));
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
        await holder.Transaction.CommitAsync();
        return id;
    }

    /// <summary>Every timestamp rule of §8.1.2 holds, read back from the database for all of the user's messages.</summary>
    private void AssertTimestampRulesHold(Guid user, int expectedRows) =>
        Assert.Equal(Enumerable.Repeat("true", expectedRows), _db.Column(
            "SELECT (expires_at > created_at AND status_changed_at >= created_at AND next_attempt_at >= created_at)::text " +
            $"FROM notification.outbox_messages WHERE recipient_user_id = '{user}'"));

    private sealed record UserRowLockHolder(Npgsql.NpgsqlConnection Connection, Npgsql.NpgsqlTransaction Transaction) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await Transaction.DisposeAsync(); // rolls back if still open
            await Connection.DisposeAsync();
        }
    }

    /// <summary>An account token in the real format: 32 random bytes, base64url (43 characters).</summary>
    private static string NewToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    /// <summary>A plaintext envelope written independently of the protector (version, big-endian ticks, RFC 9562 recipient, token).</summary>
    private static byte[] Envelope(byte version, Guid recipient, string token, DateTimeOffset notAfter)
    {
        var envelope = new byte[68];
        envelope[0] = version;
        BinaryPrimitives.WriteInt64BigEndian(envelope.AsSpan(1, 8), notAfter.UtcTicks);
        Convert.FromHexString(recipient.ToString("N")).CopyTo(envelope, 9); // the canonical text order is the network order
        Encoding.ASCII.GetBytes(token).CopyTo(envelope, 25);
        return envelope;
    }

    private static bool Contains(byte[] haystack, byte[] needle) => haystack.AsSpan().IndexOf(needle) >= 0;

    private sealed class RolledBack : Exception;
}
