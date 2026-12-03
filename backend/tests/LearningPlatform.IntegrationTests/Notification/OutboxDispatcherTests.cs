using System.Collections.Concurrent;
using System.Data.Common;
using System.Globalization;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Notification;
using LearningPlatform.Application.Notification.Dispatch;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Domain.Notification;
using LearningPlatform.IntegrationTests.Infrastructure;
using LearningPlatform.IntegrationTests.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Serilog.Events;

namespace LearningPlatform.IntegrationTests.Notification;

/// <summary>
/// G1 S2: the dispatcher's host on its own disposable database (Testcontainers): the adjustable application clock, a
/// <see cref="GatedEmailSender"/> in place of the configured sender, an interceptor that can make chosen statements fail
/// (a crash or an outage at a precise point) and every application log event captured. G1 S3: a fixed retry jitter, so
/// every backoff delay is exact.
/// </summary>
public class OutboxDispatcherApiFactory : AuthApiFactory
{
    public GatedEmailSender Emails { get; } = new();

    public FailingCommands FailingCommands { get; } = new();

    public CapturedLogEvents Logs { get; } = new();

    public FixedRetryJitter Jitter { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IEmailSender>(Emails);
            services.AddSingleton<IOutboxRetryJitter>(Jitter);
            services.AddSingleton<ILogEventSink>(Logs);
            services.ConfigureDbContext<LearningPlatform.Infrastructure.Persistence.AppDbContext>(options => options.AddInterceptors(FailingCommands));
        });
    }
}

/// <summary>Makes every database command whose text matches <see cref="FailWhen"/> fail before it reaches the database.</summary>
public sealed class FailingCommands : DbCommandInterceptor
{
    public Func<string, bool>? FailWhen { get; set; }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Check(command);
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Check(command);
        return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }

    private void Check(DbCommand command)
    {
        if (FailWhen?.Invoke(command.CommandText) == true)
        {
            throw new InvalidOperationException("Simulated failure of a database command.");
        }
    }
}

/// <summary>Every Serilog event of the host (the API reads sinks from the services), rendered with its exception.</summary>
public sealed class CapturedLogEvents : ILogEventSink
{
    private readonly ConcurrentQueue<string> _events = new();

    public IReadOnlyList<string> Rendered => [.. _events];

    public void Emit(LogEvent logEvent) =>
        _events.Enqueue(logEvent.RenderMessage(CultureInfo.InvariantCulture) + " " + logEvent.Exception);
}

/// <summary>
/// G1 S2 (backend-architecture.md §8.1.10): one dispatch cycle end to end against real PostgreSQL: claim, Identity's
/// check, the send, the fenced outcome, leases on the database clock (R-1), the attempt rule (M-4) and limit (B), the
/// expiry sweep (M-2), crash recovery and the non-destructive handling of key failures. Each test starts from an empty
/// outbox; time moves only on the application clock, and a lease is made to run out in the database itself.
/// </summary>
public sealed class OutboxDispatcherTests : IClassFixture<OutboxDispatcherApiFactory>, IDisposable
{
    private readonly OutboxDispatcherApiFactory _factory;
    private readonly TestDatabase _db;

    public OutboxDispatcherTests(OutboxDispatcherApiFactory factory)
    {
        _factory = factory;
        _db = new TestDatabase(factory.PostgresConnectionString);
        _db.Execute("DELETE FROM notification.outbox_messages");
        factory.Emails.Reset();
        factory.FailingCommands.FailWhen = null;
        factory.Jitter.Value = FixedRetryJitter.DefaultValue;
    }

    public void Dispose()
    {
        _factory.Clock.Reset();
        _factory.Emails.Reset();
        _factory.FailingCommands.FailWhen = null;
        _factory.Jitter.Value = FixedRetryJitter.DefaultValue;
    }

    // ------------------------------------------------------------ the normal path

    [Fact]
    public async Task ADueMessage_IsSentOnce_ToTheRecipientReadNow_AndPurged()
    {
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, token) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);

        var result = await DispatchAsync();

        Assert.Equal(new OutboxDispatchCycleResult(0, 0, 1, 1, 0, 0, 0, 0, 0, OutboxDispatchStop.None), result);
        var email = Assert.Single(_factory.Emails.Messages);
        Assert.Equal(account.Email, email.ToAddress);
        Assert.True(email.TextBody.Contains("#token=" + token, StringComparison.Ordinal));
        Assert.Equal("Sent|true|<null>|<null>|1", RowState(id));
        Assert.Equal("<null>", _db.Single(
            $"SELECT coalesce(consumed_at::text, '<null>') FROM identity.account_tokens WHERE user_id = '{account.Id}'")); // never consumed
    }

    [Fact]
    public async Task AnInvitation_IsSentToThePendingInvitee()
    {
        var invited = await TestAccounts.CreateAsync(_factory, password: null, emailConfirmed: false);
        var (id, token) = await IssueAndEnqueueAsync(invited.Id, OutboxMessageKind.Invitation);

        await DispatchAsync();

        var email = Assert.Single(_factory.Emails.Messages);
        Assert.Equal(invited.Email, email.ToAddress);
        Assert.True(email.TextBody.Contains("#token=" + token, StringComparison.Ordinal));
        Assert.Equal("Sent|true|<null>|<null>|1", RowState(id));
    }

    /// <summary>
    /// R-1: the lease comes from the database clock, not the application's. With the application clock ten minutes
    /// ahead, the lease still ends five minutes after the database's now (read during the send).
    /// </summary>
    [Fact]
    public async Task TheLease_IsSetFromTheDatabaseClock()
    {
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, _) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);
        _factory.Clock.Advance(TimeSpan.FromMinutes(10));
        string? leaseDuringSend = null;
        _factory.Emails.Behavior = (_, _) =>
        {
            leaseDuringSend = _db.Single(
                "SELECT (lease_until BETWEEN clock_timestamp() + interval '4 minutes' AND clock_timestamp() + interval '5 minutes')::text " +
                $"FROM notification.outbox_messages WHERE id = '{id}' AND status = 'Claimed' AND claim_id IS NOT NULL");
            return Task.CompletedTask;
        };

        await DispatchAsync();

        Assert.Equal("true", leaseDuringSend);
    }

    [Fact]
    public async Task DeliveryDisabled_ClaimsNothing()
    {
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, _) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);
        _factory.Emails.CanDeliver = false;

        var result = await DispatchAsync();

        Assert.Equal((0, OutboxDispatchStop.DeliveryDisabled), (result.Claimed, result.Stop));
        Assert.Equal("Pending|false|<null>|<null>|0", RowState(id));
    }

    // ------------------------------------------------------------ crash recovery (mandatory)

    /// <summary>
    /// Mandatory: the provider accepts, then the worker dies before recording Sent (the Sent statement fails). The message
    /// stays Claimed with its attempt and payload; once its lease has run out in the database, the next cycle takes it
    /// over and sends it again (at least once: two emails), then records Sent with two attempts.
    /// </summary>
    [Fact]
    public async Task ProviderAcceptsThenTheWorkerCrashes_TheMessageIsSentAgainAfterTheLease()
    {
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, token) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);
        _factory.FailingCommands.FailWhen = sql => sql.Contains("SET status = 'Sent'", StringComparison.Ordinal);

        var crashed = await DispatchAsync();

        Assert.Equal((1, 0, OutboxDispatchStop.Failure), (_factory.Emails.Messages.Count, crashed.Sent, crashed.Stop));
        Assert.Equal("Claimed|false|set|set|1", RowState(id));

        _factory.FailingCommands.FailWhen = null;
        Assert.Equal(0, (await DispatchAsync()).Claimed); // the lease is still live: nobody takes it over
        ExpireLease(id);
        var recovered = await DispatchAsync();

        Assert.Equal((1, 1), (recovered.Claimed, recovered.Sent));
        Assert.Equal(2, _factory.Emails.Messages.Count);
        Assert.All(_factory.Emails.Messages, email => Assert.True(email.TextBody.Contains("#token=" + token, StringComparison.Ordinal)));
        Assert.Equal("Sent|true|<null>|<null>|2", RowState(id));
    }

    /// <summary>
    /// Mandatory: worker A claims; its lease runs out; worker B takes over and sends. Every later statement of A (Sent,
    /// release, dead letter, cancel, expire) changes nothing.
    /// </summary>
    [Fact]
    public async Task AStaleWorker_ChangesNothing_AfterItsLeaseWasTakenOver()
    {
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, _) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);
        var workerA = Assert.IsType<ClaimedOutboxMessage>(await ClaimAsync());
        ExpireLease(id);

        var workerB = await DispatchAsync();

        Assert.Equal((1, 1), (workerB.Claimed, workerB.Sent));
        Assert.Equal("Sent|true|<null>|<null>|2", RowState(id));
        Assert.Equal(new[] { false, false, false, false, false }, await AllFencedWritesAsync(workerA.Claim));
        Assert.Equal("Sent|true|<null>|<null>|2", RowState(id));
        Assert.Single(_factory.Emails.Messages);
    }

    [Fact]
    public async Task EveryClaimedStateChange_IsFencedByTheClaimId()
    {
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, _) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);
        var claimed = Assert.IsType<ClaimedOutboxMessage>(await ClaimAsync());
        var before = _db.Single($"SELECT claim_id::text FROM notification.outbox_messages WHERE id = '{id}'");

        var results = await AllFencedWritesAsync(new OutboxClaim(id, Guid.NewGuid()));

        Assert.Equal([false, false, false, false, false], results);
        Assert.Equal("Claimed|false|set|set|1", RowState(id));
        Assert.Equal(before, _db.Single($"SELECT claim_id::text FROM notification.outbox_messages WHERE id = '{id}'"));
        Assert.Equal(claimed.Claim.ClaimId.ToString(), before);
    }

    // ------------------------------------------------------------ the attempt limit (decision B)

    /// <summary>
    /// G1 S3 with G1 S2's limit: every retry after a provider failure follows the full-jitter backoff exactly (fixed jitter
    /// 0.5: half of min(1 h, 1 min × 2^(n − 1))), is not due a moment earlier, and the 8th failure dead-letters without a
    /// ninth send. An invitation (7 days), so no retry is parked at the expiry.
    /// </summary>
    [Fact]
    public async Task EightProviderFailures_FollowTheBackoff_ThenDeadLetter_WithoutANinthSend()
    {
        _factory.Clock.FreezeAt(TestTimeProvider.WholeSecondNow()); // exact instants (PostgreSQL keeps microseconds)
        var invited = await TestAccounts.CreateAsync(_factory, password: null, emailConfirmed: false);
        var (id, _) = await IssueAndEnqueueAsync(invited.Id, OutboxMessageKind.Invitation);
        _factory.Emails.Behavior = (_, _) => Task.FromException(new IOException("provider outage"));
        var expectedMinutes = new[] { 0.5, 1, 2, 4, 8, 16, 30 };

        for (var attempt = 1; attempt <= 7; attempt++)
        {
            var failedAt = _factory.Clock.GetUtcNow();
            var result = await DispatchAsync();
            Assert.Equal((1, 1), (result.Claimed, result.Released));
            Assert.Equal($"Pending|false|<null>|<null>|{attempt}", RowState(id));
            var due = _db.Instant($"SELECT next_attempt_at FROM notification.outbox_messages WHERE id = '{id}'");
            Assert.Equal(failedAt.AddMinutes(expectedMinutes[attempt - 1]), due);

            _factory.Clock.FreezeAt(due.AddSeconds(-1));
            Assert.Equal(0, (await DispatchAsync()).Claimed); // not due a moment before the backoff ends
            _factory.Clock.FreezeAt(due);
        }

        var last = await DispatchAsync();
        _factory.Clock.Advance(TimeSpan.FromHours(2));
        var after = await DispatchAsync();

        Assert.Equal(1, last.DeadLettered);
        Assert.Equal("DeadLettered|false|<null>|<null>|8", RowState(id));
        Assert.Equal((0, 8), (after.Claimed, _factory.Emails.Calls));
    }

    /// <summary>
    /// G1 S3 (D-S3-2): a retry whose backoff would end at or after the message's expiry is parked at the expiry: Pending,
    /// payload kept, never claimed again; at the expiry the existing sweep expires it and purges the payload. No further
    /// provider call, and nothing re-drives it.
    /// </summary>
    [Fact]
    public async Task ARetryDueAtOrAfterTheExpiry_IsParked_ThenExpiredAndPurgedBySweep()
    {
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, _) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);
        var expiresAt = _db.Instant($"SELECT expires_at FROM notification.outbox_messages WHERE id = '{id}'");
        _factory.Clock.FreezeAt(expiresAt.AddSeconds(-30)); // still valid; the first backoff (up to 1 min) would pass the expiry
        _factory.Jitter.Value = 0.9;
        _factory.Emails.Behavior = (_, _) => Task.FromException(new IOException("provider outage"));

        var failed = await DispatchAsync();

        Assert.Equal((1, 1), (failed.Claimed, failed.Released));
        Assert.Equal("Pending|false|<null>|<null>|1", RowState(id)); // payload kept while parked
        Assert.Equal(expiresAt, _db.Instant($"SELECT next_attempt_at FROM notification.outbox_messages WHERE id = '{id}'"));

        _factory.Clock.FreezeAt(expiresAt.AddTicks(-10));
        Assert.Equal(0, (await DispatchAsync()).Claimed); // parked: never due while unexpired

        _factory.Clock.FreezeAt(expiresAt);
        var swept = await DispatchAsync();

        Assert.Equal((1, 0), (swept.Swept, swept.Claimed));
        Assert.Equal("Expired|true|<null>|<null>|1", RowState(id)); // payload purged by the sweep
        Assert.Equal(1, _factory.Emails.Calls);
    }

    /// <summary>
    /// G1 S3 (D-S3-1): with a jittered delay of zero the failed message is due again at once, but the same cycle never
    /// claims it again; the next cycle does.
    /// </summary>
    [Fact]
    public async Task AMessageDueAgainAtOnce_IsNotClaimedTwiceInOneCycle_ButInTheNext()
    {
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, _) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);
        _factory.Jitter.Value = 0;
        _factory.Emails.Behavior = (_, _) => Task.FromException(new IOException("provider outage"));

        var first = await DispatchAsync();

        Assert.Equal((1, 1, 1), (first.Claimed, first.Released, _factory.Emails.Calls));
        Assert.Equal("true", _db.Single(
            $"SELECT (next_attempt_at <= '{_factory.Clock.GetUtcNow():O}'::timestamptz)::text FROM notification.outbox_messages WHERE id = '{id}'"));

        var second = await DispatchAsync();

        Assert.Equal((1, 2), (second.Claimed, _factory.Emails.Calls));
        Assert.Equal("Pending|false|<null>|<null>|2", RowState(id));
    }

    [Fact]
    public async Task ACrashDuringTheEighthAttempt_IsDeadLetteredAfterTheLease_WithoutAnotherSend()
    {
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, _) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);
        _db.Execute($"UPDATE notification.outbox_messages SET attempts = 7 WHERE id = '{id}'");
        _factory.FailingCommands.FailWhen = sql => sql.Contains("SET status = 'Sent'", StringComparison.Ordinal);
        await DispatchAsync();
        Assert.Equal("Claimed|false|set|set|8", RowState(id));

        _factory.FailingCommands.FailWhen = null;
        ExpireLease(id);
        var result = await DispatchAsync();

        Assert.Equal((1, 0), (result.Exhausted, result.Claimed));
        Assert.Equal("DeadLettered|false|<null>|<null>|8", RowState(id));
        Assert.Equal(1, _factory.Emails.Calls);
    }

    [Fact]
    public async Task TheAttemptLimitStatement_CoversPendingAndExpiredLeases_ButNeverALiveLease()
    {
        var pending = InsertRaw(await NewUserAsync(), "Pending", attempts: 8);
        var expiredLease = InsertRaw(await NewUserAsync(), "Claimed", attempts: 8, lease: "clock_timestamp() - interval '1 second'");
        var liveLease = InsertRaw(await NewUserAsync(), "Claimed", attempts: 8, lease: "clock_timestamp() + interval '5 minutes'");
        var belowLimit = InsertRaw(await NewUserAsync(), "Pending", attempts: 7, dueInMinutes: 30);

        var result = await DispatchAsync();

        Assert.Equal((2, 0), (result.Exhausted, result.Claimed));
        Assert.Equal("DeadLettered|false|<null>|<null>|8", RowState(pending));
        Assert.Equal("DeadLettered|false|<null>|<null>|8", RowState(expiredLease));
        Assert.Equal("Claimed|false|set|set|8", RowState(liveLease));
        Assert.Equal("Pending|false|<null>|<null>|7", RowState(belowLimit));
    }

    // ------------------------------------------------------------ expiry (M-2)

    [Fact]
    public async Task TheSweep_ExpiresAndPurgesPendingDeadLetteredAndExpiredLeases_ButNeverALiveLease()
    {
        const string past = "interval '-1 hour'";
        var pending = InsertRaw(await NewUserAsync(), "Pending", attempts: 0, expiresIn: past);
        var deadLettered = InsertRaw(await NewUserAsync(), "DeadLettered", attempts: 3, expiresIn: past);
        var expiredLease = InsertRaw(await NewUserAsync(), "Claimed", attempts: 1, expiresIn: past, lease: "clock_timestamp() - interval '1 second'");
        var liveLease = InsertRaw(await NewUserAsync(), "Claimed", attempts: 1, expiresIn: past, lease: "clock_timestamp() + interval '5 minutes'");
        var unexpired = InsertRaw(await NewUserAsync(), "DeadLettered", attempts: 1);

        var result = await DispatchAsync();

        Assert.Equal((3, 0), (result.Swept, result.Claimed));
        Assert.Equal("Expired|true|<null>|<null>|0", RowState(pending));
        Assert.Equal("Expired|true|<null>|<null>|3", RowState(deadLettered));
        Assert.Equal("Expired|true|<null>|<null>|1", RowState(expiredLease));
        Assert.Equal("Claimed|false|set|set|1", RowState(liveLease));
        Assert.Equal("DeadLettered|false|<null>|<null>|1", RowState(unexpired));
        Assert.Equal("0", _db.Single(
            "SELECT count(*) FROM notification.outbox_messages WHERE status = 'Expired' AND status_changed_at < created_at"));
    }

    [Fact]
    public async Task AMessagePastItsExpiry_IsNeverClaimed_ButSwept()
    {
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, _) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);
        _factory.Clock.Advance(TimeSpan.FromMinutes(61));

        var result = await DispatchAsync();

        Assert.Equal((1, 0), (result.Swept, result.Claimed));
        Assert.Equal("Expired|true|<null>|<null>|0", RowState(id));
        Assert.Empty(_factory.Emails.Messages);
    }

    // ------------------------------------------------------------ Identity's check

    [Fact]
    public async Task ASupersededToken_IsCancelledAndPurged_WithoutSending()
    {
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, _) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);
        await IssueOnlyAsync(account.Id, AccountTokenPurpose.PasswordReset); // a newer token, without an email

        var result = await DispatchAsync();

        Assert.Equal(1, result.Cancelled);
        Assert.Equal("Cancelled|true|<null>|<null>|0", RowState(id));
        Assert.Empty(_factory.Emails.Messages);
    }

    [Fact]
    public async Task AnAccountThatNoLongerQualifies_IsCancelledAndPurged_WithoutSending()
    {
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, _) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);
        _db.Execute($"UPDATE identity.users SET status = 'Blocked' WHERE id = '{account.Id}'");

        var result = await DispatchAsync();

        Assert.Equal(1, result.Cancelled);
        Assert.Equal("Cancelled|true|<null>|<null>|0", RowState(id));
        Assert.Empty(_factory.Emails.Messages);
    }

    // ------------------------------------------------------------ key failures: never destructive

    [Fact]
    public async Task AnUnidentifiableKey_HoldsTheMessage_KeepsThePayload_AndGivesTheAttemptBack()
    {
        var now = TestTimeProvider.WholeSecondNow();
        _factory.Clock.FreezeAt(now);
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, _) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);
        _db.Execute($"UPDATE notification.outbox_messages SET protected_payload = decode('{UnidentifiablePayloadHex}', 'hex') WHERE id = '{id}'");

        var result = await DispatchAsync();

        Assert.Equal((1, OutboxDispatchStop.None), (result.Released, result.Stop));
        Assert.Equal("Pending|false|<null>|<null>|0", RowState(id));
        Assert.Equal(UnidentifiablePayloadHex, _db.Single($"SELECT encode(protected_payload, 'hex') FROM notification.outbox_messages WHERE id = '{id}'"));
        Assert.Equal(now.AddMinutes(5), _db.Instant($"SELECT next_attempt_at FROM notification.outbox_messages WHERE id = '{id}'"));
        Assert.Empty(_factory.Emails.Messages);

        // A newer token's email still supersedes it.
        await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);
        Assert.Equal("Cancelled|true|<null>|<null>|0", RowState(id));
    }

    [Fact]
    public async Task ATamperedPayload_IsDeadLettered_KeepingThePayloadUntilItsExpiry()
    {
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, _) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);
        _db.Execute(
            "UPDATE notification.outbox_messages SET protected_payload = set_byte(protected_payload, length(protected_payload) - 1, " +
            $"get_byte(protected_payload, length(protected_payload) - 1) # 1) WHERE id = '{id}'");

        var result = await DispatchAsync();

        Assert.Equal(1, result.DeadLettered);
        Assert.Equal("DeadLettered|false|<null>|<null>|0", RowState(id));
        Assert.Empty(_factory.Emails.Messages);

        _factory.Clock.Advance(TimeSpan.FromMinutes(61));
        Assert.Equal(1, (await DispatchAsync()).Swept);
        Assert.Equal("Expired|true|<null>|<null>|0", RowState(id));
    }

    // ------------------------------------------------------------ the provider and the checks before sending

    /// <summary>
    /// A provider that never answers and ignores cancellation: the dispatcher stops waiting at the timeout, keeps the
    /// attempt and retries after a minute. The abandoned send ending later (with a failure) changes nothing.
    /// </summary>
    [Fact]
    public async Task AProviderThatNeverAnswers_IsAbandonedAtTheTimeout_AndItsLateEndChangesNothing()
    {
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, _) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);
        var hanging = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _factory.Emails.Behavior = (_, _) => hanging.Task;

        var result = await DispatchAsync(OutboxDispatchSettings.Default with
        {
            ProviderTimeout = TimeSpan.FromMilliseconds(300),
            MinimumLeaseBeforeSend = TimeSpan.FromSeconds(31),
        });

        Assert.Equal((1, 1, 0), (result.Claimed, result.Released, result.Sent));
        Assert.Equal("Pending|false|<null>|<null>|1", RowState(id));
        var before = string.Join('|', Assert.Single(_db.Rows(
            $"SELECT status, attempts, next_attempt_at::text, status_changed_at::text FROM notification.outbox_messages WHERE id = '{id}'")));

        hanging.SetException(new IOException("late provider failure"));
        await Task.Yield();

        Assert.Equal(before, string.Join('|', Assert.Single(_db.Rows(
            $"SELECT status, attempts, next_attempt_at::text, status_changed_at::text FROM notification.outbox_messages WHERE id = '{id}'"))));
        Assert.Empty(_factory.Emails.Messages);
    }

    [Fact]
    public async Task AShutdownRightAfterTheProviderAccepted_StillRecordsSent()
    {
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, _) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);
        using var shutdown = new CancellationTokenSource();
        _factory.Emails.Behavior = (_, _) =>
        {
            shutdown.Cancel();
            return Task.CompletedTask;
        };

        var result = await DispatchAsync(cancellationToken: shutdown.Token);

        Assert.Equal((1, OutboxDispatchStop.Cancelled), (result.Sent, result.Stop));
        Assert.Equal("Sent|true|<null>|<null>|1", RowState(id));
    }

    [Fact]
    public async Task TooLittleLeaseLeft_ReleasesTheMessage_WithItsAttemptGivenBack_WithoutSending()
    {
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, _) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);

        var result = await DispatchAsync(OutboxDispatchSettings.Default with { Lease = TimeSpan.FromMinutes(2) });

        Assert.Equal(OutboxDispatchStop.InsufficientLease, result.Stop);
        Assert.Equal("Pending|false|<null>|<null>|0", RowState(id));
        Assert.Equal(0, _factory.Emails.Calls);
    }

    [Fact]
    public async Task ADatabaseFailureInIdentitysCheck_ReleasesUnchanged_WithItsAttemptGivenBack_AndEndsTheCycle()
    {
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, _) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);
        _factory.FailingCommands.FailWhen = sql => sql.Contains("identity.account_tokens", StringComparison.Ordinal);

        var result = await DispatchAsync();

        Assert.Equal((1, OutboxDispatchStop.Failure), (result.Released, result.Stop));
        Assert.Equal("Pending|false|<null>|<null>|0", RowState(id));
        Assert.Equal("true", _db.Single($"SELECT (next_attempt_at = created_at)::text FROM notification.outbox_messages WHERE id = '{id}'"));
        Assert.Equal(0, _factory.Emails.Calls);
    }

    /// <summary>No token, recipient address or payload reaches the logs, on the success path or the failure paths.</summary>
    [Fact]
    public async Task NoTokenAddressOrPayload_ReachesTheLogs()
    {
        var account = await TestAccounts.CreateAsync(_factory);
        var (id, token) = await IssueAndEnqueueAsync(account.Id, OutboxMessageKind.PasswordReset);
        var payload = _db.Single($"SELECT encode(protected_payload, 'hex') FROM notification.outbox_messages WHERE id = '{id}'");
        var failOnce = true;
        _factory.Emails.Behavior = (message, _) =>
        {
            if (failOnce)
            {
                failOnce = false;
                throw new IOException($"provider rejected {message.ToAddress}: {message.TextBody}");
            }

            return Task.CompletedTask;
        };

        await DispatchAsync();
        _factory.Clock.Advance(TimeSpan.FromSeconds(61));
        await DispatchAsync();

        Assert.Equal("Sent", _db.Single($"SELECT status FROM notification.outbox_messages WHERE id = '{id}'"));
        var logs = string.Join('\n', _factory.Logs.Rendered);
        Assert.False(logs.Contains(token, StringComparison.Ordinal));
        Assert.False(logs.Contains(account.Email, StringComparison.OrdinalIgnoreCase));
        Assert.False(logs.Contains(payload, StringComparison.OrdinalIgnoreCase));
    }

    // ------------------------------------------------------------ helpers

    /// <summary>160 bytes that are no Data Protection payload (no magic header): the key cannot be identified.</summary>
    private static readonly string UnidentifiablePayloadHex = string.Concat(Enumerable.Repeat("ab", 160));

    private async Task<Guid> NewUserAsync() => (await TestAccounts.CreateAsync(_factory)).Id;

    private async Task<OutboxDispatchCycleResult> DispatchAsync(OutboxDispatchSettings? settings = null, CancellationToken cancellationToken = default)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var handler = settings is null
            ? scope.ServiceProvider.GetRequiredService<DispatchDueMessagesHandler>()
            : ActivatorUtilities.CreateInstance<DispatchDueMessagesHandler>(scope.ServiceProvider, settings);
        return await handler.DispatchAsync(cancellationToken);
    }

    private async Task<ClaimedOutboxMessage?> ClaimAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IOutboxDispatchRepository>();
        return await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(ct =>
            repository.ClaimNextAsync(_factory.Clock.GetUtcNow(), OutboxDispatchSettings.Default.Lease, OutboxDispatchSettings.MaxAttempts, [], ct));
    }

    /// <summary>Sent, release, dead letter, cancel, expire: each in its own transaction, as a stale worker would.</summary>
    private async Task<bool[]> AllFencedWritesAsync(OutboxClaim claim)
    {
        var now = _factory.Clock.GetUtcNow();
        Func<IOutboxDispatchRepository, CancellationToken, Task<bool>>[] writes =
        [
            (repository, ct) => repository.MarkSentAsync(claim, now, ct),
            (repository, ct) => repository.ReleaseAsync(claim, giveBackAttempt: true, nextAttemptAt: null, now, ct),
            (repository, ct) => repository.DeadLetterAsync(claim, giveBackAttempt: false, now, ct),
            (repository, ct) => repository.CloseAsync(claim, OutboxMessageStatus.Cancelled, now, ct),
            (repository, ct) => repository.CloseAsync(claim, OutboxMessageStatus.Expired, now, ct),
        ];
        var results = new List<bool>();
        foreach (var write in writes)
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IOutboxDispatchRepository>();
            results.Add(await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(ct => write(repository, ct)));
        }

        return [.. results];
    }

    /// <summary>Issues a real token and enqueues its email in the same transaction (as slice S5 will). Returns the message id and the token.</summary>
    private async Task<(Guid Id, string Token)> IssueAndEnqueueAsync(Guid userId, OutboxMessageKind kind)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IAccountTokenStore>();
        var outbox = scope.ServiceProvider.GetRequiredService<INotificationOutbox>();
        var purpose = kind == OutboxMessageKind.Invitation ? AccountTokenPurpose.Invitation : AccountTokenPurpose.PasswordReset;
        var token = await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(async ct =>
        {
            var issued = await tokens.IssueAsync(userId, purpose, ct);
            await outbox.EnqueueAccountTokenEmailAsync(new AccountTokenEmail(kind, userId, issued.Value, issued.ExpiresAt), ct);
            return issued.Value;
        });
        var id = Guid.Parse(_db.Single(
            $"SELECT id::text FROM notification.outbox_messages WHERE recipient_user_id = '{userId}' AND kind = '{kind}' AND status = 'Pending'"));
        return (id, token);
    }

    private async Task IssueOnlyAsync(Guid userId, AccountTokenPurpose purpose)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IAccountTokenStore>();
        await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(ct => tokens.IssueAsync(userId, purpose, ct));
    }

    /// <summary>Makes a claim's lease run out on the database clock (time cannot be moved there).</summary>
    private void ExpireLease(Guid id) => _db.Execute(
        $"UPDATE notification.outbox_messages SET lease_until = clock_timestamp() - interval '1 second' WHERE id = '{id}' AND status = 'Claimed'");

    /// <summary>A raw message created two hours ago (a Claimed one with <paramref name="lease"/> and a claim id).</summary>
    private Guid InsertRaw(
        Guid user, string status, int attempts, string expiresIn = "interval '1 hour'", string? lease = null, int dueInMinutes = 0)
    {
        var id = Guid.NewGuid();
        var (leaseValue, claim) = status == "Claimed" ? (lease ?? "clock_timestamp() + interval '5 minutes'", "gen_random_uuid()") : ("NULL", "NULL");
        _db.Execute(
            "INSERT INTO notification.outbox_messages (id, kind, recipient_user_id, protected_payload, status, created_at, expires_at, " +
            "status_changed_at, next_attempt_at, attempts, lease_until, claim_id) " +
            $"VALUES ('{id}', 'PasswordReset', '{user}', decode('0102030405', 'hex'), '{status}', now() - interval '2 hours', now() + {expiresIn}, " +
            $"now() - interval '2 hours', now() + interval '{dueInMinutes} minutes', {attempts}, {leaseValue}, {claim})");
        return id;
    }

    /// <summary>status | payload purged | lease | claim id | attempts.</summary>
    private string RowState(Guid id) => string.Join('|', Assert.Single(_db.Rows(
        "SELECT status, (protected_payload IS NULL)::text, CASE WHEN lease_until IS NULL THEN '<null>' ELSE 'set' END, " +
        $"CASE WHEN claim_id IS NULL THEN '<null>' ELSE 'set' END, attempts FROM notification.outbox_messages WHERE id = '{id}'")));
}
