using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Domain.Notification;

namespace LearningPlatform.Application.Notification.Dispatch;

/// <summary>
/// One dispatch cycle of the email outbox (G1 S2; backend-architecture.md §8.1.10). Nothing schedules it yet (Hangfire is
/// slice S4) and no flow enqueues yet (slice S5). In order:
/// <list type="number">
/// <item>Delivery disabled: nothing happens.</item>
/// <item>The expiry sweep, then the attempt limit, each in its own short transaction.</item>
/// <item>Up to <see cref="OutboxDispatchSettings.MaxMessagesPerCycle"/> messages, one after another: claim (one
/// transaction), open the payload, Identity's read-only check, the checks before sending, the provider call (outside any
/// transaction, bounded by <see cref="OutboxDispatchSettings.ProviderTimeout"/>), and one fenced outcome write.</item>
/// </list>
/// Delivery is at least once: a crash after the provider accepted sends the email again after the lease, bounded by the
/// attempt limit (provider idempotency is a slice S7 requirement). Outcomes decided before the provider call give the
/// attempt back (M-4). No payload is purged before its expiry except when it is sent, superseded or no longer current.
/// Nothing is cached across messages or cycles, and nothing is logged: the result holds counts only.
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
    private readonly TimeProvider _timeProvider;

    public DispatchDueMessagesHandler(
        ITransactionRunner transactions,
        IOutboxDispatchRepository messages,
        IAccountTokenPayloadProtector protector,
        IAccountTokenDispatchCheck dispatchCheck,
        IAccountEmails emails,
        IEmailSender emailSender,
        OutboxDispatchSettings settings,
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
        _timeProvider = timeProvider;
    }

    private enum SendOutcome
    {
        Accepted,
        NotSubmitted,
        Failed,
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
            return tally.Result(OutboxDispatchStop.DeliveryDisabled);
        }

        var now = Now();
        tally.Swept = await _transactions.ExecuteAsync(ct => _messages.ExpireDueAsync(now, _settings.BatchSize, ct), cancellationToken);
        tally.Exhausted = await _transactions.ExecuteAsync(
            ct => _messages.DeadLetterExhaustedAsync(_settings.MaxAttempts, now, _settings.BatchSize, ct), cancellationToken);

        for (var processed = 0; processed < _settings.MaxMessagesPerCycle; processed++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return tally.Result(OutboxDispatchStop.Cancelled);
            }

            // The lease starts at the database during the claim statement, so measuring from here errs on the safe side.
            var claimStarted = _timeProvider.GetTimestamp();
            var claimed = await _transactions.ExecuteAsync(
                ct => _messages.ClaimNextAsync(Now(), _settings.Lease, _settings.MaxAttempts, ct), cancellationToken);
            if (claimed is null)
            {
                break;
            }

            tally.Claimed++;
            var stop = await ProcessAsync(claimed, claimStarted, tally, cancellationToken);
            if (stop != OutboxDispatchStop.None)
            {
                return tally.Result(stop);
            }
        }

        return tally.Result(OutboxDispatchStop.None);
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
                return await CloseAsync(claim, OutboxMessageStatus.Expired, tally);
            }
            else if (opened == TokenPayloadResult.Invalid)
            {
                // M-1: a permanent failure stops automatic processing; the payload stays until the sweep (D1).
                return Count(await FinishAsync(ct => _messages.DeadLetterAsync(claim, giveBackAttempt: true, Now(), ct)), tally, () => tally.DeadLettered++);
            }
            else if (opened == TokenPayloadResult.KeyRingUnavailable)
            {
                // A condition of this host: release unchanged (due again as soon as the ring is back) and end the cycle.
                var released = Count(await ReleaseAsync(claim, giveBackAttempt: true, nextAttemptAt: null), tally, () => tally.Released++);
                return released == OutboxDispatchStop.None ? OutboxDispatchStop.KeyRingUnavailable : released;
            }
            else
            {
                // KeyUnavailable, or an outcome this code does not know: never destructive, held for a while.
                return Count(
                    await ReleaseAsync(claim, giveBackAttempt: true, nextAttemptAt: Now() + _settings.KeyUnavailableHold), tally, () => tally.Released++);
            }

            recipient = await _dispatchCheck.FindRecipientAsync(message.RecipientUserId, PurposeOf(message.Kind), token, cycle);
        }
        catch (Exception exception)
        {
            // R-2: anything failing before the provider call (a database error, shutdown) releases the message unchanged,
            // gives the attempt back and ends the cycle. If even that fails, the lease recovers the message.
            var released = Count(await ReleaseAsync(claim, giveBackAttempt: true, nextAttemptAt: null), tally, () => tally.Released++);
            return released != OutboxDispatchStop.None ? released
                : exception is OperationCanceledException && cycle.IsCancellationRequested ? OutboxDispatchStop.Cancelled
                : OutboxDispatchStop.Failure;
        }

        if (recipient is null)
        {
            // The token was superseded, consumed or expired, or the account no longer qualifies: never send it.
            return await CloseAsync(claim, OutboxMessageStatus.Cancelled, tally);
        }

        if (cycle.IsCancellationRequested)
        {
            var released = Count(await ReleaseAsync(claim, giveBackAttempt: true, nextAttemptAt: null), tally, () => tally.Released++);
            return released == OutboxDispatchStop.None ? OutboxDispatchStop.Cancelled : released;
        }

        // The provider call and the result write must both fit in what is left of the lease (monotonic clock, R-1).
        if (_settings.Lease - _timeProvider.GetElapsedTime(claimStarted) < _settings.MinimumLeaseBeforeSend)
        {
            var released = Count(await ReleaseAsync(claim, giveBackAttempt: true, nextAttemptAt: null), tally, () => tally.Released++);
            return released == OutboxDispatchStop.None ? OutboxDispatchStop.InsufficientLease : released;
        }

        // The expiry, checked again immediately before sending.
        if (message.ExpiresAt <= Now())
        {
            return await CloseAsync(claim, OutboxMessageStatus.Expired, tally);
        }

        var outcome = await SendAsync(message.Kind, recipient, token, message.ExpiresAt, cycle);
        var stop = outcome switch
        {
            SendOutcome.Accepted => Count(await FinishAsync(ct => _messages.MarkSentAsync(claim, Now(), ct)), tally, () => tally.Sent++),
            SendOutcome.NotSubmitted => ReleasedThen(
                Count(await ReleaseAsync(claim, giveBackAttempt: true, nextAttemptAt: null), tally, () => tally.Released++),
                OutboxDispatchStop.DeliveryDisabled),

            // The provider may have accepted: the attempt is kept. The last allowed attempt dead-letters (decision B).
            _ when message.Attempts >= _settings.MaxAttempts =>
                Count(await FinishAsync(ct => _messages.DeadLetterAsync(claim, giveBackAttempt: false, Now(), ct)), tally, () => tally.DeadLettered++),
            _ => Count(
                await ReleaseAsync(claim, giveBackAttempt: false, nextAttemptAt: Now() + _settings.ProviderFailureRetryDelay),
                tally, () => tally.Released++),
        };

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
            return SendOutcome.Failed;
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
    private async Task<OutboxDispatchStop> CloseAsync(OutboxClaim claim, OutboxMessageStatus status, Tally tally) =>
        Count(
            await FinishAsync(ct => _messages.CloseAsync(claim, status, Now(), ct)),
            tally,
            status == OutboxMessageStatus.Expired ? () => tally.Expired++ : () => tally.Cancelled++);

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

    private static OutboxDispatchStop Count(bool? written, Tally tally, Action onWritten)
    {
        switch (written)
        {
            case true:
                onWritten();
                return OutboxDispatchStop.None;
            case false:
                tally.Fenced++;
                return OutboxDispatchStop.None;
            default:
                return OutboxDispatchStop.Failure;
        }
    }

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
