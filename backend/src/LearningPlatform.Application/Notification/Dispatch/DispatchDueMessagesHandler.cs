using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Domain.Notification;

namespace LearningPlatform.Application.Notification.Dispatch;

/// <summary>
/// One dispatch cycle of the email outbox (G1 S2, with the S3 backoff, per-cycle exclusion and metrics;
/// backend-architecture.md §8.1.10, §8.1.11). Nothing schedules it yet (Hangfire is slice S4) and no flow enqueues yet
/// (slice S5). In order:
/// <list type="number">
/// <item>Delivery disabled: nothing happens.</item>
/// <item>The expiry sweep, then the attempt limit, each in its own short transaction; then one read-only backlog read
/// for the gauges (G1 S4a), whose failure never changes the cycle.</item>
/// <item>Up to <see cref="OutboxDispatchSettings.MaxMessagesPerCycle"/> messages, one after another: claim (one
/// transaction), open the payload, Identity's read-only check, the checks before sending, the provider call (outside any
/// transaction, bounded by <see cref="OutboxDispatchSettings.ProviderTimeout"/>), and one fenced outcome write. A message
/// already claimed in this cycle is never claimed again in it (D-S3-1).</item>
/// </list>
/// A provider failure below the attempt limit is retried after a full-jitter backoff (G1-4); a retry that would fall at or
/// after the message's expiry is parked until then, and the sweep expires it (D-S3-2).
/// Delivery is at least once: a crash after the provider accepted sends the email again after the lease, bounded by the
/// attempt limit (provider idempotency is a slice S7 requirement). Outcomes decided before the provider call give the
/// attempt back (M-4). No payload is purged before its expiry except when it is sent, superseded or no longer current.
/// Nothing is cached across messages or cycles, and nothing is logged: the result holds counts only. Metric calls
/// (<see cref="IOutboxDispatchMetrics"/>) run outside every transaction and never between the lease-budget check and
/// the provider call; the provider's metric runs only after the provider outcome's write has completed. They are
/// isolated against exceptions only (a failing metric never changes an outcome), not against latency: they are
/// synchronous and have no timeout, so a blocking listener delays the cycle. If such a delay lets the lease run out
/// before a later write, the claim-id fencing rejects that stale write and lease recovery takes over (at least once).
/// </summary>
public sealed class DispatchDueMessagesHandler
{
    private readonly ITransactionRunner _transactions;
    private readonly IOutboxDispatchRepository _messages;
    private readonly IAccountTokenPayloadProtector _protector;
    private readonly IAccountTokenDispatchCheck _dispatchCheck;
    private readonly IAccountEmails _emails;
    private readonly IEmailSender _emailSender;
    private readonly OutboxDispatchSettings _settings;
    private readonly IOutboxRetryJitter _jitter;
    private readonly IOutboxDispatchMetrics _metrics;
    private readonly TimeProvider _timeProvider;

    public DispatchDueMessagesHandler(
        ITransactionRunner transactions,
        IOutboxDispatchRepository messages,
        IAccountTokenPayloadProtector protector,
        IAccountTokenDispatchCheck dispatchCheck,
        IAccountEmails emails,
        IEmailSender emailSender,
        OutboxDispatchSettings settings,
        IOutboxRetryJitter jitter,
        IOutboxDispatchMetrics metrics,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        _transactions = transactions;
        _messages = messages;
        _protector = protector;
        _dispatchCheck = dispatchCheck;
        _emails = emails;
        _emailSender = emailSender;
        _settings = settings;
        _jitter = jitter;
        _metrics = metrics;
        _timeProvider = timeProvider;
    }

    private enum SendOutcome
    {
        Accepted,
        NotSubmitted,
        Failed,
        TimedOut,
    }

    /// <summary>
    /// Runs one cycle. <paramref name="cancellationToken"/> is the cycle's (shutdown) token: it stops the cycle between
    /// messages and cancels the provider call, but never an outcome write, which has its own bounded token.
    /// </summary>
    public async Task<OutboxDispatchCycleResult> DispatchAsync(CancellationToken cancellationToken = default)
    {
        var tally = new Tally();
        if (!_emailSender.CanDeliver)
        {
            return End(tally, OutboxDispatchStop.DeliveryDisabled);
        }

        var now = Now();
        tally.Swept = await _transactions.ExecuteAsync(ct => _messages.ExpireDueAsync(now, _settings.BatchSize, ct), cancellationToken);
        tally.Exhausted = await _transactions.ExecuteAsync(
            ct => _messages.DeadLetterExhaustedAsync(OutboxDispatchSettings.MaxAttempts, now, _settings.BatchSize, ct), cancellationToken);
        Record(metrics => metrics.BatchesCompleted(tally.Swept, tally.Exhausted));
        await ObserveBacklogAsync(cancellationToken);

        // D-S3-1: the messages this cycle claimed; none is claimed twice in one cycle.
        var claimedIds = new List<Guid>(_settings.MaxMessagesPerCycle);
        for (var processed = 0; processed < _settings.MaxMessagesPerCycle; processed++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return End(tally, OutboxDispatchStop.Cancelled);
            }

            // The lease starts at the database during the claim statement, so measuring from here errs on the safe side.
            var claimStarted = _timeProvider.GetTimestamp();
            var excluded = claimedIds.ToArray();
            var claimed = await _transactions.ExecuteAsync(
                ct => _messages.ClaimNextAsync(Now(), _settings.Lease, OutboxDispatchSettings.MaxAttempts, excluded, ct), cancellationToken);
            if (claimed is null)
            {
                break;
            }

            claimedIds.Add(claimed.Claim.MessageId);
            tally.Claimed++;
            Record(metrics => metrics.MessageClaimed(claimed.Kind, claimed.Takeover));
            var stop = await ProcessAsync(claimed, claimStarted, tally, cancellationToken);
            if (stop != OutboxDispatchStop.None)
            {
                return End(tally, stop);
            }
        }

        return End(tally, OutboxDispatchStop.None);
    }

    private async Task<OutboxDispatchStop> ProcessAsync(ClaimedOutboxMessage message, long claimStarted, Tally tally, CancellationToken cycle)
    {
        var claim = message.Claim;
        string token;
        AccountEmailRecipient? recipient;
        try
        {
            var opened = _protector.Unprotect(message.Kind, message.RecipientUserId, message.ProtectedPayload);
            if (opened is TokenPayloadResult.Valid valid)
            {
                token = valid.Token;
            }
            else if (opened == TokenPayloadResult.Expired)
            {
                return await CloseAsync(message, OutboxMessageStatus.Expired, tally);
            }
            else if (opened == TokenPayloadResult.Invalid)
            {
                // M-1: a permanent failure stops automatic processing; the payload stays until the sweep (D1).
                Record(metrics => metrics.PayloadUnprotectFailed(OutboxPayloadFailure.Invalid));
                return Count(
                    await FinishAsync(ct => _messages.DeadLetterAsync(claim, giveBackAttempt: true, Now(), ct)),
                    tally, () => tally.DeadLettered++, message.Kind, OutboxDispatchOutcome.DeadLetteredInvalid);
            }
            else if (opened == TokenPayloadResult.KeyRingUnavailable)
            {
                // A condition of this host: release unchanged (due again as soon as the ring is back) and end the cycle.
                Record(metrics => metrics.PayloadUnprotectFailed(OutboxPayloadFailure.KeyRingUnavailable));
                var released = await ReleaseUnchangedAsync(message, tally);
                return released == OutboxDispatchStop.None ? OutboxDispatchStop.KeyRingUnavailable : released;
            }
            else
            {
                // KeyUnavailable, or an outcome this code does not know: never destructive, held for a while.
                var failure = opened == TokenPayloadResult.KeyUnavailable ? OutboxPayloadFailure.KeyUnavailable : OutboxPayloadFailure.Unknown;
                Record(metrics => metrics.PayloadUnprotectFailed(failure));
                return Count(
                    await ReleaseAsync(claim, giveBackAttempt: true, nextAttemptAt: Now() + _settings.KeyUnavailableHold),
                    tally, () => tally.Released++, message.Kind, OutboxDispatchOutcome.Held);
            }

            recipient = await _dispatchCheck.FindRecipientAsync(message.RecipientUserId, PurposeOf(message.Kind), token, cycle);
        }
        catch (Exception exception)
        {
            // R-2: anything failing before the provider call (a database error, shutdown) releases the message unchanged,
            // gives the attempt back and ends the cycle. If even that fails, the lease recovers the message.
            var released = await ReleaseUnchangedAsync(message, tally);
            return released != OutboxDispatchStop.None ? released
                : exception is OperationCanceledException && cycle.IsCancellationRequested ? OutboxDispatchStop.Cancelled
                : OutboxDispatchStop.Failure;
        }

        if (recipient is null)
        {
            // The token was superseded, consumed or expired, or the account no longer qualifies: never send it.
            return await CloseAsync(message, OutboxMessageStatus.Cancelled, tally);
        }

        if (cycle.IsCancellationRequested)
        {
            var released = await ReleaseUnchangedAsync(message, tally);
            return released == OutboxDispatchStop.None ? OutboxDispatchStop.Cancelled : released;
        }

        // The provider call and the result write must both fit in what is left of the lease (monotonic clock, R-1).
        if (_settings.Lease - _timeProvider.GetElapsedTime(claimStarted) < _settings.MinimumLeaseBeforeSend)
        {
            var released = await ReleaseUnchangedAsync(message, tally);
            return released == OutboxDispatchStop.None ? OutboxDispatchStop.InsufficientLease : released;
        }

        // The expiry, checked again immediately before sending.
        if (message.ExpiresAt <= Now())
        {
            return await CloseAsync(message, OutboxMessageStatus.Expired, tally);
        }

        var sendStarted = _timeProvider.GetTimestamp();
        var outcome = await SendAsync(message.Kind, recipient, token, message.ExpiresAt, cycle);
        var sendDuration = _timeProvider.GetElapsedTime(sendStarted);

        // The provider's outcome is written first; its metric is recorded only afterwards (S3 review F1), so no metric
        // callback runs between the provider's answer and the write that records it.
        var stop = outcome switch
        {
            SendOutcome.Accepted => Count(
                await FinishAsync(ct => _messages.MarkSentAsync(claim, Now(), ct)),
                tally, () => tally.Sent++, message.Kind, OutboxDispatchOutcome.Sent),
            SendOutcome.NotSubmitted => ReleasedThen(await ReleaseUnchangedAsync(message, tally), OutboxDispatchStop.DeliveryDisabled),

            // The provider may have accepted: the attempt is kept. The last allowed attempt dead-letters (decision B).
            _ when message.Attempts >= OutboxDispatchSettings.MaxAttempts => Count(
                await FinishAsync(ct => _messages.DeadLetterAsync(claim, giveBackAttempt: false, Now(), ct)),
                tally, () => tally.DeadLettered++, message.Kind, OutboxDispatchOutcome.DeadLetteredAttempts),
            _ => await RetryAsync(message, tally),
        };
        Record(metrics => metrics.ProviderCalled(message.Kind, ResultOf(outcome), sendDuration));

        return stop == OutboxDispatchStop.None && cycle.IsCancellationRequested ? OutboxDispatchStop.Cancelled : stop;
    }

    /// <summary>
    /// Calls the provider outside any transaction and waits at most <see cref="OutboxDispatchSettings.ProviderTimeout"/>,
    /// even if the provider ignores cancellation (the wait itself is not cancelled by shutdown, so an accepted send is
    /// still recorded). The send's own cancellation source is disposed, and its eventual exception observed, by a
    /// continuation that captures only that source: it never touches the database, retries or logs. A send abandoned
    /// after the timeout may still reach the provider; the claim id fences every database write, and duplicates stay
    /// within the attempt limit.
    /// </summary>
    private async Task<SendOutcome> SendAsync(
        OutboxMessageKind kind, AccountEmailRecipient recipient, string token, DateTimeOffset expiresAt, CancellationToken cycle)
    {
        var providerSource = CancellationTokenSource.CreateLinkedTokenSource(cycle);
        Task send;
        try
        {
            send = kind switch
            {
                OutboxMessageKind.PasswordReset => _emails.SendPasswordResetAsync(recipient, token, expiresAt, providerSource.Token),
                OutboxMessageKind.Invitation => _emails.SendInvitationAsync(recipient, token, expiresAt, providerSource.Token),
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown outbox message kind."),
            };
        }
        catch (Exception exception)
        {
            send = Task.FromException(exception);
        }

        _ = send.ContinueWith(
            static (task, state) =>
            {
                _ = task.Exception;
                ((CancellationTokenSource)state!).Dispose();
            },
            providerSource,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

        try
        {
            await send.WaitAsync(_settings.ProviderTimeout, _timeProvider, CancellationToken.None);
            return SendOutcome.Accepted;
        }
        catch (TimeoutException) when (!send.IsCompleted)
        {
            TryCancel(providerSource);
            return SendOutcome.TimedOut;
        }
        catch (EmailDeliveryUnavailableException)
        {
            // By contract nothing was submitted (delivery is disabled).
            return SendOutcome.NotSubmitted;
        }
        catch (Exception)
        {
            return SendOutcome.Failed;
        }
    }

    private static void TryCancel(CancellationTokenSource source)
    {
        try
        {
            source.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The send completed meanwhile and its continuation disposed the source.
        }
        catch (AggregateException)
        {
            // A provider's cancellation callback failed; the send is abandoned either way.
        }
    }

    /// <summary>Claimed → Cancelled or Expired, decided before the provider call (attempt given back, payload purged).</summary>
    private async Task<OutboxDispatchStop> CloseAsync(ClaimedOutboxMessage message, OutboxMessageStatus status, Tally tally)
    {
        var expired = status == OutboxMessageStatus.Expired;
        return Count(
            await FinishAsync(ct => _messages.CloseAsync(message.Claim, status, Now(), ct)),
            tally,
            expired ? () => tally.Expired++ : () => tally.Cancelled++,
            message.Kind,
            expired ? OutboxDispatchOutcome.Expired : OutboxDispatchOutcome.Cancelled);
    }

    /// <summary>Claimed → Pending with the attempt given back and the due time unchanged (a stop before the provider).</summary>
    private async Task<OutboxDispatchStop> ReleaseUnchangedAsync(ClaimedOutboxMessage message, Tally tally) =>
        Count(
            await ReleaseAsync(message.Claim, giveBackAttempt: true, nextAttemptAt: null),
            tally, () => tally.Released++, message.Kind, OutboxDispatchOutcome.Released);

    /// <summary>
    /// A provider failure or timeout below the attempt limit (the attempt is kept): retried after a full-jitter backoff
    /// (G1-4). A retry that would fall at or after the message's expiry is parked at the expiry instead (D-S3-2): it is
    /// never claimed again (a claim needs an unexpired message), and the sweep expires it and purges its payload.
    /// </summary>
    private async Task<OutboxDispatchStop> RetryAsync(ClaimedOutboxMessage message, Tally tally)
    {
        var delay = OutboxRetryBackoff.Delay(message.Attempts, _settings.RetryBaseDelay, _settings.RetryMaxDelay, _jitter.NextUnitInterval());
        var next = Now() + delay;
        var parked = next >= message.ExpiresAt;
        if (parked)
        {
            next = message.ExpiresAt;
        }

        var written = await ReleaseAsync(message.Claim, giveBackAttempt: false, nextAttemptAt: next);
        if (written == true && !parked)
        {
            Record(metrics => metrics.RetryScheduled(message.Kind, delay));
        }

        return Count(
            written, tally, () => tally.Released++, message.Kind, parked ? OutboxDispatchOutcome.RetryParked : OutboxDispatchOutcome.RetryScheduled);
    }

    private Task<bool?> ReleaseAsync(OutboxClaim claim, bool giveBackAttempt, DateTimeOffset? nextAttemptAt) =>
        FinishAsync(ct => _messages.ReleaseAsync(claim, giveBackAttempt, nextAttemptAt, Now(), ct));

    /// <summary>
    /// One fenced outcome write in its own transaction, with its own bounded token that is never linked to the cycle's
    /// (shutdown) token. <c>true</c>: written; <c>false</c>: fenced (the claim is no longer this worker's); <c>null</c>:
    /// the write failed, and the lease recovers the message.
    /// </summary>
    private async Task<bool?> FinishAsync(Func<CancellationToken, Task<bool>> write)
    {
        using var bounded = new CancellationTokenSource(_settings.ResultWriteTimeout, _timeProvider);
        try
        {
            return await _transactions.ExecuteAsync(write, bounded.Token);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private OutboxDispatchStop Count(bool? written, Tally tally, Action onWritten, OutboxMessageKind kind, OutboxDispatchOutcome outcome)
    {
        switch (written)
        {
            case true:
                onWritten();
                Record(metrics => metrics.OutcomeRecorded(kind, outcome));
                return OutboxDispatchStop.None;
            case false:
                tally.Fenced++;
                Record(metrics => metrics.OutcomeRecorded(kind, OutboxDispatchOutcome.Fenced));
                return OutboxDispatchStop.None;
            default:
                Record(metrics => metrics.OutcomeRecorded(kind, OutboxDispatchOutcome.WriteFailed));
                return OutboxDispatchStop.Failure;
        }
    }

    /// <summary>
    /// G1 S4a: the backlog gauges' one read per cycle, in its own short read-only transaction, before any claim. It
    /// never changes the cycle: a failed read only makes the gauges stop reporting until the next successful read, and is
    /// itself counted; a cancellation during the read (shutdown) is not a failure, is not counted and keeps the last
    /// snapshot, and the cycle then stops as Cancelled as before. The clock skew is the application clock (the midpoint
    /// between a timestamp before the transaction begins and one after it commits) minus PostgreSQL's
    /// <c>clock_timestamp()</c>: a measurement, never a threshold, uncertain by up to about half of the begin, query and
    /// commit round trips together.
    /// </summary>
    private async Task ObserveBacklogAsync(CancellationToken cancellationToken)
    {
        OutboxBacklog backlog;
        var before = Now();
        try
        {
            backlog = await _transactions.ExecuteAsync(ct => _messages.ReadBacklogAsync(before, ct), cancellationToken);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            // Shutdown, not a failed read: nothing is counted and the last snapshot is kept; the loop below then stops the
            // cycle as Cancelled before any claim.
            return;
        }
        catch (Exception)
        {
            Record(metrics => metrics.BacklogUnavailable());
            return;
        }

        var after = Now();
        var midpoint = before + ((after - before) / 2);
        var oldestDueAge = backlog.OldestDueAt is { } oldest && oldest < before ? before - oldest : TimeSpan.Zero;
        Record(metrics => metrics.BacklogObserved(backlog.Due, backlog.Scheduled, oldestDueAge, midpoint - backlog.DatabaseNow));
    }

    private OutboxDispatchCycleResult End(Tally tally, OutboxDispatchStop stop)
    {
        Record(metrics => metrics.CycleCompleted(stop));
        return tally.Result(stop);
    }

    /// <summary>
    /// Every metric call goes through here (G1 S3): a metric implementation or listener that throws never changes a
    /// provider call, a write, a retry, a release, a dead letter or the cycle's result. Nothing is logged.
    /// </summary>
    private void Record(Action<IOutboxDispatchMetrics> record)
    {
        try
        {
            record(_metrics);
        }
        catch (Exception)
        {
            // Metrics are best effort by design.
        }
    }

    private static OutboxProviderResult ResultOf(SendOutcome outcome) => outcome switch
    {
        SendOutcome.Accepted => OutboxProviderResult.Accepted,
        SendOutcome.NotSubmitted => OutboxProviderResult.NotSubmitted,
        SendOutcome.TimedOut => OutboxProviderResult.TimedOut,
        _ => OutboxProviderResult.Failed,
    };

    private static OutboxDispatchStop ReleasedThen(OutboxDispatchStop released, OutboxDispatchStop stop) =>
        released == OutboxDispatchStop.None ? stop : released;

    private static AccountTokenPurpose PurposeOf(OutboxMessageKind kind) => kind switch
    {
        OutboxMessageKind.PasswordReset => AccountTokenPurpose.PasswordReset,
        OutboxMessageKind.Invitation => AccountTokenPurpose.Invitation,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown outbox message kind."),
    };

    private DateTimeOffset Now() => _timeProvider.GetUtcNow();

    private sealed class Tally
    {
        public int Swept { get; set; }

        public int Exhausted { get; set; }

        public int Claimed { get; set; }

        public int Sent { get; set; }

        public int Released { get; set; }

        public int Cancelled { get; set; }

        public int Expired { get; set; }

        public int DeadLettered { get; set; }

        public int Fenced { get; set; }

        public OutboxDispatchCycleResult Result(OutboxDispatchStop stop) =>
            new(Swept, Exhausted, Claimed, Sent, Released, Cancelled, Expired, DeadLettered, Fenced, stop);
    }
}
