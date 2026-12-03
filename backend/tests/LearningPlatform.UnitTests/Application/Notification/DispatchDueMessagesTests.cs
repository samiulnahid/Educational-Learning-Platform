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
/// fencing, the separate result-write token and the abandoned send. The SQL, the database clock and the races are covered
/// by the integration tests.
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

        Assert.Equal(["sweep:100", "exhaust:8", "claim:00:05:00", "sent", "claim:00:05:00"], _repository.Calls);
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
    public async Task AProviderFailure_KeepsTheAttempt_AndRetriesAfterOneMinute()
    {
        _emails.Behavior = (_, _) => Task.FromException(new IOException("provider down"));
        _repository.Enqueue(Message(attempts: 3));

        var result = await Handler().DispatchAsync();

        Assert.Contains($"release:giveBack=False:next={Now.AddMinutes(1):O}", _repository.Calls);
        Assert.Equal((1, 0), (result.Released, result.Sent));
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

        Assert.Contains($"release:giveBack=False:next={Now.AddMinutes(1):O}", _repository.Calls);
        Assert.Equal((1, 0, OutboxDispatchStop.None), (result.Released, result.Sent, result.Stop));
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
                TimeSpan.FromMinutes(5), 8, 10),
            (settings.Lease, settings.ProviderTimeout, settings.MinimumLeaseBeforeSend, settings.ResultWriteTimeout,
                settings.ProviderFailureRetryDelay, settings.KeyUnavailableHold, settings.MaxAttempts, settings.MaxMessagesPerCycle));
        settings.Validate();
    }

    [Fact]
    public void InconsistentSettings_AreRefused()
    {
        Assert.Throws<InvalidOperationException>(() => (Settings() with { MinimumLeaseBeforeSend = TimeSpan.FromSeconds(89) }).Validate());
        Assert.Throws<InvalidOperationException>(() => (Settings() with { Lease = TimeSpan.FromSeconds(119) }).Validate());
        Assert.Throws<InvalidOperationException>(() => (Settings() with { MaxAttempts = 0 }).Validate());
        Assert.Throws<InvalidOperationException>(() => Handler(Settings() with { ResultWriteTimeout = TimeSpan.Zero }));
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
        new(_transactions, _repository, _protector, _check, _emails, _sender, settings ?? Settings(), _time);

    private static ClaimedOutboxMessage Message(
        OutboxMessageKind kind = OutboxMessageKind.PasswordReset, int attempts = 1, DateTimeOffset? expiresAt = null) =>
        new(new OutboxClaim(Guid.NewGuid(), Guid.NewGuid()), kind, Guid.NewGuid(), [1, 2, 3, 4], expiresAt ?? Now.AddHours(1), attempts);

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

        public bool WritesApply { get; set; } = true;

        public Exception? WriteFailure { get; set; }

        public CancellationToken LastWriteToken { get; private set; }

        public int Remaining => _due.Count;

        public void Enqueue(ClaimedOutboxMessage message) => _due.Enqueue(message);

        public Task<int> ExpireDueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken = default) =>
            Record($"sweep:{limit}", 0);

        public Task<int> DeadLetterExhaustedAsync(int maxAttempts, DateTimeOffset now, int limit, CancellationToken cancellationToken = default) =>
            Record($"exhaust:{maxAttempts}", 0);

        public Task<ClaimedOutboxMessage?> ClaimNextAsync(DateTimeOffset now, TimeSpan lease, int maxAttempts, CancellationToken cancellationToken = default) =>
            Record($"claim:{lease:c}", _due.Count > 0 ? _due.Dequeue() : null);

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

    private sealed class FakeSender : IEmailSender
    {
        public bool CanDeliver { get; set; } = true;

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
