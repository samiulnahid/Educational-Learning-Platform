using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Notification;
using LearningPlatform.Application.Notification.Dispatch;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Domain.Notification;
using LearningPlatform.UnitTests.TestSupport;

namespace LearningPlatform.UnitTests.Application.Notification;

/// <summary>
/// G1 S2: the dispatcher's decision table with fakes (backend-architecture.md §8.1.10): every payload outcome, the
/// Identity check, the checks before sending, the provider outcomes, the attempt give-back and the attempt limit, the
/// fencing, the separate result-write token and the abandoned send. G1 S3: the full-jitter backoff, parking at the expiry,
/// the per-cycle exclusion and the metric hooks, including their isolation (a throwing metric changes nothing). The SQL,
/// the database clock and the races are covered by the integration tests.
/// </summary>
public sealed class DispatchDueMessagesTests
{
    private const string Token = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8"; // synthetic, 43 base64url characters
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);
    private static readonly AccountEmailRecipient Recipient = new("person@example.com", "Person", "en");

    private readonly FakeTransactionRunner _transactions = new();
    private readonly FakeDispatchRepository _repository;
    private readonly FakeProtector _protector = new();
    private readonly FakeDispatchCheck _check = new();
    private readonly FakeEmails _emails = new();
    private readonly FakeSender _sender = new();
    private readonly SettableTime _time = new(Now);
    private readonly FakeJitter _jitter = new();
    private IOutboxDispatchMetrics _metrics = new RecordingMetrics();

    public DispatchDueMessagesTests() => _repository = new FakeDispatchRepository(_transactions);

    // ------------------------------------------------------------ the cycle

    [Fact]
    public async Task DeliveryDisabled_DoesNothingAtAll()
    {
        _sender.CanDeliver = false;
        _repository.Enqueue(Message());

        var result = await Handler().DispatchAsync();

        Assert.Equal(OutboxDispatchStop.DeliveryDisabled, result.Stop);
        Assert.Empty(_repository.Calls);
        Assert.Empty(_emails.Sent);
    }

    [Fact]
    public async Task ACycle_SweepsThenAppliesTheAttemptLimit_ThenClaims_EachInsideATransaction()
    {
        _repository.Enqueue(Message());

        var result = await Handler().DispatchAsync();

        Assert.Equal(["sweep:100", "exhaust:8", "backlog", "claim:00:05:00", "sent", "claim:00:05:00"], _repository.Calls);
        Assert.True(_transactions.AllInside);
        Assert.Equal(new OutboxDispatchCycleResult(0, 0, 1, 1, 0, 0, 0, 0, 0, OutboxDispatchStop.None), result);
        var sent = Assert.Single(_emails.Sent);
        Assert.Equal((OutboxMessageKind.PasswordReset, Recipient), (sent.Kind, sent.Recipient));
        Assert.True(sent.Token == Token);
    }

    [Fact]
    public async Task ACycle_ProcessesAtMostTheLimit_OneAfterAnother()
    {
        for (var i = 0; i < 12; i++)
        {
            _repository.Enqueue(Message());
        }

        var result = await Handler().DispatchAsync();

        Assert.Equal(10, result.Claimed);
        Assert.Equal(10, _emails.Sent.Count);
        Assert.Equal(2, _repository.Remaining);
        Assert.Equal(0, _emails.MaxConcurrent - 1);
    }

    [Fact]
    public async Task TheKind_MapsToItsTokenPurpose_AndItsEmail()
    {
        _repository.Enqueue(Message(OutboxMessageKind.Invitation));

        await Handler().DispatchAsync();

        Assert.Equal(AccountTokenPurpose.Invitation, Assert.Single(_check.Purposes));
        Assert.Equal(OutboxMessageKind.Invitation, Assert.Single(_emails.Sent).Kind);
    }

    // ------------------------------------------------------------ payload outcomes (before the provider: attempt given back)

    [Fact]
    public async Task AnExpiredPayload_ClosesAsExpired_WithoutSending()
    {
        _protector.Result = TokenPayloadResult.Expired;
        _repository.Enqueue(Message());

        var result = await Handler().DispatchAsync();

        Assert.Contains("close:Expired", _repository.Calls);
        Assert.Equal(1, result.Expired);
        Assert.Empty(_emails.Sent);
        Assert.Empty(_check.Purposes);
    }

    [Fact]
    public async Task AnInvalidPayload_IsDeadLettered_WithItsAttemptGivenBack_AndTheCycleGoesOn()
    {
        _protector.Result = TokenPayloadResult.Invalid;
        _repository.Enqueue(Message());

        var result = await Handler().DispatchAsync();

        Assert.Contains("dead:giveBack=True", _repository.Calls);
        Assert.Equal((1, OutboxDispatchStop.None), (result.DeadLettered, result.Stop));
        Assert.Equal("claim:00:05:00", _repository.Calls[^1]); // went on to the next claim
        Assert.Empty(_emails.Sent);
    }

    [Fact]
    public async Task AnUnavailableKey_HoldsTheMessageForFiveMinutes_WithItsAttemptGivenBack()
    {
        _protector.Result = TokenPayloadResult.KeyUnavailable;
        _repository.Enqueue(Message());

        var result = await Handler().DispatchAsync();

        Assert.Contains($"release:giveBack=True:next={Now.AddMinutes(5):O}", _repository.Calls);
        Assert.Equal((1, OutboxDispatchStop.None), (result.Released, result.Stop));
        Assert.Empty(_emails.Sent);
    }

    [Fact]
    public async Task AnUnavailableKeyRing_ReleasesUnchanged_WithItsAttemptGivenBack_AndEndsTheCycle()
    {
        _protector.Result = TokenPayloadResult.KeyRingUnavailable;
        _repository.Enqueue(Message());
        _repository.Enqueue(Message());

        var result = await Handler().DispatchAsync();

        Assert.Equal("release:giveBack=True:next=unchanged", _repository.Calls[^1]);
        Assert.Equal((1, OutboxDispatchStop.KeyRingUnavailable), (result.Claimed, result.Stop));
        Assert.Equal(1, _repository.Remaining);
    }

    [Fact]
    public async Task ATokenThatIsNoLongerCurrent_IsCancelled_WithoutSending()
    {
        _check.Recipient = null;
        _repository.Enqueue(Message());

        var result = await Handler().DispatchAsync();

        Assert.Contains("close:Cancelled", _repository.Calls);
        Assert.Equal(1, result.Cancelled);
        Assert.Empty(_emails.Sent);
    }

    [Fact]
    public async Task AFailureBeforeTheProvider_ReleasesUnchanged_WithItsAttemptGivenBack_AndEndsTheCycle()
    {
        _check.Failure = new InvalidOperationException("database down");
        _repository.Enqueue(Message());
        _repository.Enqueue(Message());

        var result = await Handler().DispatchAsync();

        Assert.Equal("release:giveBack=True:next=unchanged", _repository.Calls[^1]);
        Assert.Equal(OutboxDispatchStop.Failure, result.Stop);
        Assert.Empty(_emails.Sent);
    }

    // ------------------------------------------------------------ checks before sending

    [Fact]
    public async Task TooLittleLeaseLeft_ReleasesUnchanged_WithItsAttemptGivenBack_WithoutSending()
    {
        _repository.Enqueue(Message());

        // Lease equal to the minimum: any time spent since the claim leaves too little.
        var result = await Handler(Settings() with { Lease = Settings().MinimumLeaseBeforeSend }).DispatchAsync();

        Assert.Equal("release:giveBack=True:next=unchanged", _repository.Calls[^1]);
        Assert.Equal(OutboxDispatchStop.InsufficientLease, result.Stop);
        Assert.Empty(_emails.Sent);
    }

    [Fact]
    public async Task ATokenThatExpiresBeforeTheSend_IsClosedAsExpired_WithoutSending()
    {
        _repository.Enqueue(Message(expiresAt: Now.AddSeconds(1)));
        _check.OnCheck = () => _time.Set(Now.AddSeconds(1)); // the clock reaches expires_at during the Identity check

        var result = await Handler().DispatchAsync();

        Assert.Contains("close:Expired", _repository.Calls);
        Assert.Equal(1, result.Expired);
        Assert.Empty(_emails.Sent);
    }

    [Fact]
    public async Task AShutdownBeforeTheSend_ReleasesUnchanged_WithItsAttemptGivenBack()
    {
        using var shutdown = new CancellationTokenSource();
        _repository.Enqueue(Message());
        _check.OnCheck = shutdown.Cancel;

        var result = await Handler().DispatchAsync(shutdown.Token);

        Assert.Equal("release:giveBack=True:next=unchanged", _repository.Calls[^1]);
        Assert.Equal(OutboxDispatchStop.Cancelled, result.Stop);
        Assert.Empty(_emails.Sent);
    }

    // ------------------------------------------------------------ provider outcomes

    [Fact]
    public async Task AProviderFailure_KeepsTheAttempt_AndRetriesAfterTheFullJitterBackoff()
    {
        _emails.Behavior = (_, _) => Task.FromException(new IOException("provider down"));
        _repository.Enqueue(Message(attempts: 3)); // ceiling min(1 h, 1 min × 2²) = 4 min; jitter 0.5 → 2 min

        var result = await Handler().DispatchAsync();

        Assert.Contains($"release:giveBack=False:next={Now.AddMinutes(2):O}", _repository.Calls);
        Assert.Equal((1, 0), (result.Released, result.Sent));
    }

    [Theory]
    [InlineData(1, 0.0, 0)]
    [InlineData(1, 0.5, 30)]
    [InlineData(4, 0.25, 120)]
    [InlineData(7, 0.5, 1800)] // 1 min × 2⁶ = 64 min, capped at 1 h
    public async Task TheRetryDelay_IsTheJitterTimesTheCeiling(int attempts, double jitter, int expectedSeconds)
    {
        _jitter.Value = jitter;
        _emails.Behavior = (_, _) => Task.FromException(new IOException("provider down"));
        _repository.Enqueue(Message(attempts: attempts, expiresAt: Now.AddDays(7)));

        await Handler().DispatchAsync();

        Assert.Contains($"release:giveBack=False:next={Now.AddSeconds(expectedSeconds):O}", _repository.Calls);
    }

    [Theory]
    [InlineData(0.5, 31, false)] // 30 s < 31 s: retried normally
    [InlineData(0.5, 30, true)]  // exactly at the expiry: parked
    [InlineData(0.9, 30, true)]  // 54 s, after the expiry: parked
    public async Task ARetryAtOrAfterTheExpiry_IsParkedAtTheExpiry(double jitter, int expiresInSeconds, bool parked)
    {
        _jitter.Value = jitter;
        var expiresAt = Now.AddSeconds(expiresInSeconds);
        _emails.Behavior = (_, _) => Task.FromException(new IOException("provider down"));
        _repository.Enqueue(Message(attempts: 1, expiresAt: expiresAt));

        var result = await Handler().DispatchAsync();

        var next = parked ? expiresAt : Now.AddSeconds(jitter * 60);
        Assert.Contains($"release:giveBack=False:next={next:O}", _repository.Calls);
        Assert.Equal((1, OutboxDispatchStop.None), (result.Released, result.Stop));
        var metrics = (RecordingMetrics)_metrics;
        Assert.Contains($"outcome:PasswordReset:{(parked ? "RetryParked" : "RetryScheduled")}", metrics.Calls);
        Assert.Equal(!parked, metrics.Calls.Any(call => call.StartsWith("retry:", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ACycle_NeverClaimsAMessageItAlreadyClaimed()
    {
        var first = Message();
        var second = Message();
        _repository.Enqueue(first);
        _repository.Enqueue(second);

        await Handler().DispatchAsync();

        Assert.Equal(3, _repository.Excluded.Count);
        Assert.Empty(_repository.Excluded[0]);
        Assert.Equal([first.Claim.MessageId], _repository.Excluded[1]);
        Assert.Equal([first.Claim.MessageId, second.Claim.MessageId], _repository.Excluded[2]);
    }

    [Fact]
    public async Task AProviderFailure_OnTheLastAllowedAttempt_DeadLetters_KeepingTheAttempt()
    {
        _emails.Behavior = (_, _) => Task.FromException(new IOException("provider down"));
        _repository.Enqueue(Message(attempts: 8));

        var result = await Handler().DispatchAsync();

        Assert.Contains("dead:giveBack=False", _repository.Calls);
        Assert.DoesNotContain(_repository.Calls, call => call.StartsWith("release", StringComparison.Ordinal));
        Assert.Equal(1, result.DeadLettered);
    }

    [Fact]
    public async Task DeliveryDisabledDuringTheSend_ReleasesUnchanged_WithItsAttemptGivenBack_AndEndsTheCycle()
    {
        _emails.Behavior = (_, _) => Task.FromException(new EmailDeliveryUnavailableException());
        _repository.Enqueue(Message());

        var result = await Handler().DispatchAsync();

        Assert.Equal("release:giveBack=True:next=unchanged", _repository.Calls[^1]);
        Assert.Equal(OutboxDispatchStop.DeliveryDisabled, result.Stop);
    }

    /// <summary>
    /// A provider that ignores cancellation: the dispatcher stops waiting at the timeout, cancels the provider's token,
    /// keeps the attempt and retries later. When the abandoned send finally fails, its exception is observed and its
    /// cancellation source disposed by the continuation, and nothing else happens (no database write, no retry).
    /// </summary>
    [Fact]
    public async Task AProviderThatNeverAnswers_IsAbandonedAtTheTimeout_AndItsLateEndChangesNothing()
    {
        var hanging = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken providerToken = default;
        _emails.Behavior = (_, token) =>
        {
            providerToken = token;
            return hanging.Task; // never honours the token
        };
        _repository.Enqueue(Message(attempts: 2));

        var result = await Handler(Settings() with { ProviderTimeout = TimeSpan.FromMilliseconds(200) }).DispatchAsync();

        Assert.Contains($"release:giveBack=False:next={Now.AddMinutes(1):O}", _repository.Calls); // attempt 2: 2 min × 0.5
        Assert.Equal((1, 0, OutboxDispatchStop.None), (result.Released, result.Sent, result.Stop));
        Assert.Contains("provider:PasswordReset:TimedOut", ((RecordingMetrics)_metrics).Calls);
        Assert.True(providerToken.IsCancellationRequested);
        var callsBefore = _repository.Calls.Count;

        hanging.SetException(new IOException("late failure carrying provider detail"));
        await WaitUntilDisposedAsync(providerToken);

        Assert.Equal(callsBefore, _repository.Calls.Count);
        Assert.True(hanging.Task.Exception is not null); // observed by the continuation, never rethrown
    }

    /// <summary>
    /// The result write has its own bounded token, never linked to the cycle's (shutdown) token: a shutdown right after
    /// the provider accepted still records Sent, and the cycle then stops.
    /// </summary>
    [Fact]
    public async Task AShutdownRightAfterTheProviderAccepted_StillRecordsSent()
    {
        using var shutdown = new CancellationTokenSource();
        _emails.Behavior = (_, _) =>
        {
            shutdown.Cancel();
            return Task.CompletedTask;
        };
        _repository.Enqueue(Message());
        _repository.Enqueue(Message());

        var result = await Handler().DispatchAsync(shutdown.Token);

        Assert.Equal("sent", _repository.Calls[^1]);
        Assert.False(_repository.LastWriteToken.IsCancellationRequested);
        Assert.True(_repository.LastWriteToken.CanBeCanceled); // bounded, not CancellationToken.None
        Assert.Equal((1, OutboxDispatchStop.Cancelled), (result.Sent, result.Stop));
        Assert.Equal(1, _repository.Remaining);
    }

    // ------------------------------------------------------------ fencing and failed writes

    [Fact]
    public async Task AFencedWrite_ChangesNothing_IsCounted_AndTheCycleGoesOn()
    {
        _repository.WritesApply = false;
        _repository.Enqueue(Message());
        _repository.Enqueue(Message());

        var result = await Handler().DispatchAsync();

        Assert.Equal((2, 0, 2, OutboxDispatchStop.None), (result.Claimed, result.Sent, result.Fenced, result.Stop));
    }

    [Fact]
    public async Task AFailedOutcomeWrite_EndsTheCycle_AndLeavesRecoveryToTheLease()
    {
        _repository.WriteFailure = new InvalidOperationException("database down");
        _repository.Enqueue(Message());
        _repository.Enqueue(Message());

        var result = await Handler().DispatchAsync();

        Assert.Equal((1, 0, OutboxDispatchStop.Failure), (result.Claimed, result.Sent, result.Stop));
        Assert.Equal(1, _repository.Remaining);
    }

    // ------------------------------------------------------------ settings and redaction

    [Fact]
    public void TheApprovedSettings_AreTheDefaults_AndAreConsistent()
    {
        var settings = OutboxDispatchSettings.Default;

        Assert.Equal(
            (TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(60), TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1),
                TimeSpan.FromHours(1), TimeSpan.FromMinutes(5), 10, 100),
            (settings.Lease, settings.ProviderTimeout, settings.MinimumLeaseBeforeSend, settings.ResultWriteTimeout,
                settings.RetryBaseDelay, settings.RetryMaxDelay, settings.KeyUnavailableHold, settings.MaxMessagesPerCycle, settings.BatchSize));
        Assert.Equal(8, OutboxDispatchSettings.MaxAttempts);
        Assert.Equal((TimeSpan.FromMinutes(1), TimeSpan.FromHours(1)), (OutboxDispatchSettings.MinimumRetryDelay, OutboxDispatchSettings.MaximumRetryDelay));
        settings.Validate();
    }

    [Fact]
    public void InconsistentSettings_AreRefused()
    {
        Assert.Throws<InvalidOperationException>(() => (Settings() with { MinimumLeaseBeforeSend = TimeSpan.FromSeconds(89) }).Validate());
        Assert.Throws<InvalidOperationException>(() => (Settings() with { Lease = TimeSpan.FromSeconds(119) }).Validate());
        Assert.Throws<InvalidOperationException>(() => (Settings() with { MaxMessagesPerCycle = 0 }).Validate());
        Assert.Throws<InvalidOperationException>(() => Handler(Settings() with { ResultWriteTimeout = TimeSpan.Zero }));
    }

    [Theory]
    [InlineData(59, 3600)]   // base below 1 minute
    [InlineData(0, 3600)]
    [InlineData(-60, 3600)]
    [InlineData(3601, 3601)] // base above 1 hour
    [InlineData(60, 3601)]   // maximum above 1 hour
    [InlineData(600, 599)]   // maximum below the base
    [InlineData(60, 0)]
    public void RetryDelays_OutsideG1Four_AreRefused(int baseSeconds, int maxSeconds)
    {
        var settings = Settings() with { RetryBaseDelay = TimeSpan.FromSeconds(baseSeconds), RetryMaxDelay = TimeSpan.FromSeconds(maxSeconds) };

        Assert.Throws<InvalidOperationException>(settings.Validate);
    }

    [Theory]
    [InlineData(60, 60)]
    [InlineData(60, 3600)]
    [InlineData(3600, 3600)]
    [InlineData(300, 1800)]
    public void RetryDelays_WithinG1Four_AreAccepted(int baseSeconds, int maxSeconds) =>
        (Settings() with { RetryBaseDelay = TimeSpan.FromSeconds(baseSeconds), RetryMaxDelay = TimeSpan.FromSeconds(maxSeconds) }).Validate();

    // ------------------------------------------------------------ metrics (G1 S3)

    [Fact]
    public async Task ASentMessage_RecordsOnlyFixedValues()
    {
        _repository.Enqueue(Message());

        await Handler().DispatchAsync();

        Assert.Equal(
            ["batches:0:0", "backlog:0:0:00:00:00:00:00:00", "claimed:PasswordReset:due", "outcome:PasswordReset:Sent", "provider:PasswordReset:Accepted", "cycle:None"],
            ((RecordingMetrics)_metrics).Calls);
    }

    /// <summary>
    /// S3 review F1: the provider's metric runs only after the provider outcome's write. A <c>ProviderCalled</c> callback
    /// that blocks finds that write already done, so it cannot delay it; once released, the cycle ends normally.
    /// </summary>
    [Theory]
    [InlineData(1, "accepted", "sent")]
    [InlineData(2, "failed", "release:giveBack=False:next=2026-12-03T09:01:00.0000000+00:00")]
    [InlineData(8, "failed", "dead:giveBack=False")]
    public async Task ABlockingProviderMetric_RunsOnlyAfterTheOutcomeWrite(int attempts, string provider, string write)
    {
        if (provider == "failed")
        {
            _emails.Behavior = (_, _) => Task.FromException(new IOException("provider down"));
        }

        using var entered = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        string[]? writesWhenCalled = null;
        _metrics = new BlockingProviderMetrics(() =>
        {
            writesWhenCalled = [.. _repository.Calls];
            entered.Set();
            gate.Wait(TimeSpan.FromSeconds(30));
        });
        _repository.Enqueue(Message(attempts: attempts));

        var cycle = Task.Run(() => Handler().DispatchAsync());
        Assert.True(entered.Wait(TimeSpan.FromSeconds(30)), "the provider metric was never recorded");
        Assert.False(cycle.IsCompleted); // still blocked inside the metric callback

        Assert.NotNull(writesWhenCalled);
        Assert.Equal(write, writesWhenCalled[^1]); // the outcome write had already completed
        gate.Set();
        var result = await cycle;

        Assert.Equal(OutboxDispatchStop.None, result.Stop);
        Assert.Equal(1, result.Claimed);
        Assert.Equal(write, _repository.Calls[^2]); // nothing was written while the callback blocked
        Assert.Equal("claim:00:05:00", _repository.Calls[^1]);
    }

    [Fact]
    public async Task ATakeover_AndAProviderFailure_AreRecorded()
    {
        _emails.Behavior = (_, _) => Task.FromException(new IOException("provider down"));
        _repository.Enqueue(Message(attempts: 2, takeover: true));

        await Handler().DispatchAsync();

        var calls = ((RecordingMetrics)_metrics).Calls;
        Assert.Contains("claimed:PasswordReset:takeover", calls);
        Assert.Contains("provider:PasswordReset:Failed", calls);
        Assert.Contains("retry:PasswordReset:00:01:00", calls);
        Assert.Contains("outcome:PasswordReset:RetryScheduled", calls);
    }

    // ------------------------------------------------------------ backlog gauges (G1 S4a)

    [Fact]
    public async Task TheBacklog_IsReadOncePerCycle_AfterTheBatches_BeforeAnyClaim_InsideATransaction()
    {
        for (var i = 0; i < 3; i++)
        {
            _repository.Enqueue(Message());
        }

        await Handler().DispatchAsync();

        Assert.Equal(["sweep:100", "exhaust:8", "backlog", "claim:00:05:00"], _repository.Calls.Take(4));
        Assert.Single(_repository.Calls, call => call == "backlog");
        Assert.Equal(Now, _repository.BacklogReadAt);
        Assert.True(_transactions.AllInside);
    }

    [Fact]
    public async Task TheBacklog_IsPublished_WithTheOldestDueAge_AndTheClockSkew()
    {
        // Application clock 09:00:00; PostgreSQL 2 s behind; the oldest due message due 90 s ago.
        _repository.Backlog = new OutboxBacklog(3, 2, Now.AddSeconds(-90), Now.AddSeconds(-2));

        await Handler().DispatchAsync();

        Assert.Contains("backlog:3:2:00:01:30:00:00:02", ((RecordingMetrics)_metrics).Calls);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(null)]
    public async Task TheOldestDueAge_IsNeverNegative(int? dueOffsetSeconds)
    {
        _repository.Backlog = new OutboxBacklog(0, 1, dueOffsetSeconds is { } offset ? Now.AddSeconds(-offset) : null, Now.AddSeconds(5));

        await Handler().DispatchAsync();

        Assert.Contains("backlog:0:1:00:00:00:-00:00:05", ((RecordingMetrics)_metrics).Calls);
    }

    [Fact]
    public async Task AFailedBacklogRead_IsCounted_AndNeverChangesTheCycle()
    {
        _repository.BacklogFailure = new InvalidOperationException("database down");
        _repository.Enqueue(Message());

        var result = await Handler().DispatchAsync();

        Assert.Equal(new OutboxDispatchCycleResult(0, 0, 1, 1, 0, 0, 0, 0, 0, OutboxDispatchStop.None), result);
        Assert.Equal(["sweep:100", "exhaust:8", "claim:00:05:00", "sent", "claim:00:05:00"], _repository.Calls);
        var calls = ((RecordingMetrics)_metrics).Calls;
        Assert.Contains("backlog:unavailable", calls);
        Assert.DoesNotContain(calls, call => call.StartsWith("backlog:", StringComparison.Ordinal) && call != "backlog:unavailable");
    }

    [Fact]
    public async Task ACancellationDuringTheBacklogRead_IsNotCountedAsAFailure_AndStopsTheCycleBeforeAnyClaim()
    {
        using var shutdown = new CancellationTokenSource();
        _repository.OnBacklogRead = shutdown.Cancel;
        _repository.BacklogFailure = new OperationCanceledException(shutdown.Token);
        _repository.Enqueue(Message());

        var result = await Handler().DispatchAsync(shutdown.Token);

        Assert.Equal(new OutboxDispatchCycleResult(0, 0, 0, 0, 0, 0, 0, 0, 0, OutboxDispatchStop.Cancelled), result);
        Assert.Equal(["sweep:100", "exhaust:8"], _repository.Calls);
        Assert.Empty(_emails.Sent);
        var calls = ((RecordingMetrics)_metrics).Calls;
        Assert.DoesNotContain(calls, call => call.StartsWith("backlog", StringComparison.Ordinal));
        Assert.Equal("cycle:Cancelled", calls[^1]);
    }

    [Fact]
    public async Task DeliveryDisabled_ReadsNoBacklog()
    {
        _sender.CanDeliver = false;

        await Handler().DispatchAsync();

        Assert.Null(_repository.BacklogReadAt);
        Assert.DoesNotContain(((RecordingMetrics)_metrics).Calls, call => call.StartsWith("backlog", StringComparison.Ordinal));
    }

    /// <summary>
    /// The isolation rule (G1 S3): with a metrics implementation that throws on every call, every scenario of the
    /// decision table makes exactly the same provider calls, writes and result as with working metrics.
    /// </summary>
    [Theory]
    [InlineData("sent")]
    [InlineData("retry")]
    [InlineData("parked")]
    [InlineData("deadLetterAtLimit")]
    [InlineData("invalid")]
    [InlineData("keyUnavailable")]
    [InlineData("unknownPayloadOutcome")]
    [InlineData("keyRingUnavailable")]
    [InlineData("expiredPayload")]
    [InlineData("cancelled")]
    [InlineData("failureBeforeProvider")]
    [InlineData("insufficientLease")]
    [InlineData("notSubmitted")]
    [InlineData("timeout")]
    [InlineData("fenced")]
    [InlineData("writeFailed")]
    [InlineData("deliveryDisabled")]
    public async Task AThrowingMetric_NeverChangesWhatTheDispatcherDoes(string scenario)
    {
        var withMetrics = await RunAsync(scenario, new RecordingMetrics());
        var withThrowingMetrics = await RunAsync(scenario, new ThrowingMetrics());

        Assert.Equal(withMetrics, withThrowingMetrics);
    }

    private static async Task<string> RunAsync(string scenario, IOutboxDispatchMetrics metrics)
    {
        var test = new DispatchDueMessagesTests { _metrics = metrics };
        var settings = Settings();
        var message = Message(attempts: 1);
        switch (scenario)
        {
            case "retry":
                test._emails.Behavior = (_, _) => Task.FromException(new IOException("provider down"));
                break;
            case "parked":
                test._emails.Behavior = (_, _) => Task.FromException(new IOException("provider down"));
                message = Message(attempts: 1, expiresAt: Now.AddSeconds(10));
                break;
            case "deadLetterAtLimit":
                test._emails.Behavior = (_, _) => Task.FromException(new IOException("provider down"));
                message = Message(attempts: OutboxDispatchSettings.MaxAttempts);
                break;
            case "invalid":
                test._protector.Result = TokenPayloadResult.Invalid;
                break;
            case "keyUnavailable":
                test._protector.Result = TokenPayloadResult.KeyUnavailable;
                break;
            case "unknownPayloadOutcome":
                test._protector.Result = null!; // no other outcome can be constructed; handled like KeyUnavailable
                break;
            case "keyRingUnavailable":
                test._protector.Result = TokenPayloadResult.KeyRingUnavailable;
                break;
            case "expiredPayload":
                test._protector.Result = TokenPayloadResult.Expired;
                break;
            case "cancelled":
                test._check.Recipient = null;
                break;
            case "failureBeforeProvider":
                test._check.Failure = new InvalidOperationException("database down");
                break;
            case "insufficientLease":
                settings = settings with { Lease = settings.MinimumLeaseBeforeSend };
                break;
            case "notSubmitted":
                test._emails.Behavior = (_, _) => Task.FromException(new EmailDeliveryUnavailableException());
                break;
            case "timeout":
                test._emails.Behavior = (_, _) => new TaskCompletionSource().Task;
                settings = settings with { ProviderTimeout = TimeSpan.FromMilliseconds(100) };
                break;
            case "fenced":
                test._repository.WritesApply = false;
                break;
            case "writeFailed":
                test._repository.WriteFailure = new InvalidOperationException("database down");
                break;
            case "deliveryDisabled":
                test._sender.CanDeliver = false;
                break;
        }

        test._repository.Enqueue(message);
        test._repository.Enqueue(Message(attempts: 1));
        var result = await test.Handler(settings).DispatchAsync();
        var calls = test._repository.Calls.Select(call => call.Replace(message.Claim.MessageId.ToString(), "id", StringComparison.Ordinal));
        return $"{result} | {string.Join(", ", calls)} | sent {test._emails.Sent.Count}";
    }

    [Fact]
    public void AClaimedMessage_NeverShowsItsPayload()
    {
        var message = Message();

        var text = message.ToString();

        Assert.Contains("[redacted]", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToHexString(message.ProtectedPayload), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("System.Byte", text, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------ helpers

    private static OutboxDispatchSettings Settings() => OutboxDispatchSettings.Default;

    private DispatchDueMessagesHandler Handler(OutboxDispatchSettings? settings = null) =>
        new(_transactions, _repository, _protector, _check, _emails, _sender, settings ?? Settings(), _jitter, _metrics, _time);

    private static ClaimedOutboxMessage Message(
        OutboxMessageKind kind = OutboxMessageKind.PasswordReset, int attempts = 1, DateTimeOffset? expiresAt = null, bool takeover = false) =>
        new(new OutboxClaim(Guid.NewGuid(), Guid.NewGuid()), kind, Guid.NewGuid(), [1, 2, 3, 4], expiresAt ?? Now.AddHours(1), attempts, takeover);

    private static async Task WaitUntilDisposedAsync(CancellationToken token)
    {
        // A disposed source's token refuses its wait handle; the continuation runs right after the task ends.
        for (var i = 0; i < 200; i++)
        {
            try
            {
                _ = token.WaitHandle;
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            await Task.Yield();
            await Task.Delay(10);
        }

        Assert.Fail("The provider's cancellation source was never disposed.");
    }

    private sealed class SettableTime(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public void Set(DateTimeOffset now) => _now = now;

        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class FakeDispatchRepository(FakeTransactionRunner transactions) : IOutboxDispatchRepository
    {
        private readonly Queue<ClaimedOutboxMessage> _due = new();

        public List<string> Calls { get; } = [];

        /// <summary>The message ids excluded by each claim, in order (G1 S3, D-S3-1).</summary>
        public List<Guid[]> Excluded { get; } = [];

        public bool WritesApply { get; set; } = true;

        /// <summary>What the backlog read returns (G1 S4a); <see cref="BacklogFailure"/> makes it fail instead.</summary>
        public OutboxBacklog Backlog { get; set; } = new(0, 0, null, Now);

        public Exception? BacklogFailure { get; set; }

        /// <summary>Runs inside the backlog read, before it returns or fails (for example, a shutdown).</summary>
        public Action? OnBacklogRead { get; set; }

        public DateTimeOffset? BacklogReadAt { get; private set; }

        public Exception? WriteFailure { get; set; }

        public CancellationToken LastWriteToken { get; private set; }

        public int Remaining => _due.Count;

        public void Enqueue(ClaimedOutboxMessage message) => _due.Enqueue(message);

        public Task<int> ExpireDueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken = default) =>
            Record($"sweep:{limit}", 0);

        public Task<int> DeadLetterExhaustedAsync(int maxAttempts, DateTimeOffset now, int limit, CancellationToken cancellationToken = default) =>
            Record($"exhaust:{maxAttempts}", 0);

        public Task<OutboxBacklog> ReadBacklogAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
        {
            BacklogReadAt = now;
            OnBacklogRead?.Invoke();
            return BacklogFailure is not null ? Task.FromException<OutboxBacklog>(BacklogFailure) : Record("backlog", Backlog);
        }

        public Task<ClaimedOutboxMessage?> ClaimNextAsync(
            DateTimeOffset now, TimeSpan lease, int maxAttempts, IReadOnlyCollection<Guid> excludedMessageIds, CancellationToken cancellationToken = default)
        {
            Excluded.Add([.. excludedMessageIds]);
            return Record($"claim:{lease:c}", _due.Count > 0 ? _due.Dequeue() : null);
        }

        public Task<bool> MarkSentAsync(OutboxClaim claim, DateTimeOffset now, CancellationToken cancellationToken = default) =>
            Write("sent", cancellationToken);

        public Task<bool> CloseAsync(OutboxClaim claim, OutboxMessageStatus status, DateTimeOffset now, CancellationToken cancellationToken = default) =>
            Write($"close:{status}", cancellationToken);

        public Task<bool> DeadLetterAsync(OutboxClaim claim, bool giveBackAttempt, DateTimeOffset now, CancellationToken cancellationToken = default) =>
            Write($"dead:giveBack={giveBackAttempt}", cancellationToken);

        public Task<bool> ReleaseAsync(
            OutboxClaim claim, bool giveBackAttempt, DateTimeOffset? nextAttemptAt, DateTimeOffset now, CancellationToken cancellationToken = default) =>
            Write($"release:giveBack={giveBackAttempt}:next={(nextAttemptAt is { } next ? next.ToString("O") : "unchanged")}", cancellationToken);

        private Task<T> Record<T>(string call, T result)
        {
            transactions.Touch();
            Calls.Add(call);
            return Task.FromResult(result);
        }

        private Task<bool> Write(string call, CancellationToken cancellationToken)
        {
            transactions.Touch();
            LastWriteToken = cancellationToken;
            if (WriteFailure is not null)
            {
                return Task.FromException<bool>(WriteFailure);
            }

            Calls.Add(call);
            return Task.FromResult(WritesApply);
        }
    }

    private sealed class FakeProtector : IAccountTokenPayloadProtector
    {
        public TokenPayloadResult Result { get; set; } = new TokenPayloadResult.Valid(Token);

        public byte[] Protect(OutboxMessageKind kind, Guid recipientUserId, string token, DateTimeOffset notAfter) =>
            throw new NotSupportedException();

        public TokenPayloadResult Unprotect(OutboxMessageKind kind, Guid expectedRecipientUserId, byte[] payload) => Result;
    }

    private sealed class FakeDispatchCheck : IAccountTokenDispatchCheck
    {
        public AccountEmailRecipient? Recipient { get; set; } = DispatchDueMessagesTests.Recipient;

        public Exception? Failure { get; set; }

        public Action? OnCheck { get; set; }

        public List<AccountTokenPurpose> Purposes { get; } = [];

        public Task<AccountEmailRecipient?> FindRecipientAsync(
            Guid userId, AccountTokenPurpose purpose, string token, CancellationToken cancellationToken = default)
        {
            Purposes.Add(purpose);
            OnCheck?.Invoke();
            return Failure is not null ? Task.FromException<AccountEmailRecipient?>(Failure) : Task.FromResult(Recipient);
        }
    }

    private sealed class FakeEmails : IAccountEmails
    {
        private int _concurrent;

        public List<(OutboxMessageKind Kind, AccountEmailRecipient Recipient, string Token)> Sent { get; } = [];

        public int MaxConcurrent { get; private set; }

        public Func<AccountEmailRecipient, CancellationToken, Task> Behavior { get; set; } = (_, _) => Task.CompletedTask;

        public Task SendPasswordResetAsync(AccountEmailRecipient recipient, string token, DateTimeOffset expiresAt, CancellationToken cancellationToken = default) =>
            SendAsync(OutboxMessageKind.PasswordReset, recipient, token, cancellationToken);

        public Task SendInvitationAsync(AccountEmailRecipient recipient, string token, DateTimeOffset expiresAt, CancellationToken cancellationToken = default) =>
            SendAsync(OutboxMessageKind.Invitation, recipient, token, cancellationToken);

        private async Task SendAsync(OutboxMessageKind kind, AccountEmailRecipient recipient, string token, CancellationToken cancellationToken)
        {
            MaxConcurrent = Math.Max(MaxConcurrent, Interlocked.Increment(ref _concurrent));
            try
            {
                await Behavior(recipient, cancellationToken);
                Sent.Add((kind, recipient, token));
            }
            finally
            {
                Interlocked.Decrement(ref _concurrent);
            }
        }
    }

    private sealed class FakeJitter : IOutboxRetryJitter
    {
        public double Value { get; set; } = 0.5;

        public double NextUnitInterval() => Value;
    }

    private sealed class RecordingMetrics : IOutboxDispatchMetrics
    {
        public List<string> Calls { get; } = [];

        public void CycleCompleted(OutboxDispatchStop stop) => Calls.Add($"cycle:{stop}");

        public void BatchesCompleted(int expired, int deadLetteredAtLimit) => Calls.Add($"batches:{expired}:{deadLetteredAtLimit}");

        public void MessageClaimed(OutboxMessageKind kind, bool takeover) => Calls.Add($"claimed:{kind}:{(takeover ? "takeover" : "due")}");

        public void PayloadUnprotectFailed(OutboxPayloadFailure failure) => Calls.Add($"unprotect:{failure}");

        public void ProviderCalled(OutboxMessageKind kind, OutboxProviderResult result, TimeSpan duration) => Calls.Add($"provider:{kind}:{result}");

        public void RetryScheduled(OutboxMessageKind kind, TimeSpan delay) => Calls.Add($"retry:{kind}:{delay:c}");

        public void OutcomeRecorded(OutboxMessageKind kind, OutboxDispatchOutcome outcome) => Calls.Add($"outcome:{kind}:{outcome}");

        public void BacklogObserved(long due, long scheduled, TimeSpan oldestDueAge, TimeSpan databaseClockSkew) =>
            Calls.Add($"backlog:{due}:{scheduled}:{oldestDueAge:c}:{databaseClockSkew:c}");

        public void BacklogUnavailable() => Calls.Add("backlog:unavailable");
    }

    private sealed class BlockingProviderMetrics(Action onProviderCalled) : IOutboxDispatchMetrics
    {
        public void CycleCompleted(OutboxDispatchStop stop)
        {
        }

        public void BatchesCompleted(int expired, int deadLetteredAtLimit)
        {
        }

        public void MessageClaimed(OutboxMessageKind kind, bool takeover)
        {
        }

        public void PayloadUnprotectFailed(OutboxPayloadFailure failure)
        {
        }

        public void ProviderCalled(OutboxMessageKind kind, OutboxProviderResult result, TimeSpan duration) => onProviderCalled();

        public void RetryScheduled(OutboxMessageKind kind, TimeSpan delay)
        {
        }

        public void OutcomeRecorded(OutboxMessageKind kind, OutboxDispatchOutcome outcome)
        {
        }

        public void BacklogObserved(long due, long scheduled, TimeSpan oldestDueAge, TimeSpan databaseClockSkew)
        {
        }

        public void BacklogUnavailable()
        {
        }
    }

    private sealed class ThrowingMetrics : IOutboxDispatchMetrics
    {
        public void CycleCompleted(OutboxDispatchStop stop) => throw new InvalidOperationException("metrics down");

        public void BatchesCompleted(int expired, int deadLetteredAtLimit) => throw new InvalidOperationException("metrics down");

        public void MessageClaimed(OutboxMessageKind kind, bool takeover) => throw new InvalidOperationException("metrics down");

        public void PayloadUnprotectFailed(OutboxPayloadFailure failure) => throw new InvalidOperationException("metrics down");

        public void ProviderCalled(OutboxMessageKind kind, OutboxProviderResult result, TimeSpan duration) =>
            throw new InvalidOperationException("metrics down");

        public void RetryScheduled(OutboxMessageKind kind, TimeSpan delay) => throw new InvalidOperationException("metrics down");

        public void OutcomeRecorded(OutboxMessageKind kind, OutboxDispatchOutcome outcome) => throw new InvalidOperationException("metrics down");

        public void BacklogObserved(long due, long scheduled, TimeSpan oldestDueAge, TimeSpan databaseClockSkew) =>
            throw new InvalidOperationException("metrics down");

        public void BacklogUnavailable() => throw new InvalidOperationException("metrics down");
    }

    private sealed class FakeSender : IEmailSender
    {
        public bool CanDeliver { get; set; } = true;

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
