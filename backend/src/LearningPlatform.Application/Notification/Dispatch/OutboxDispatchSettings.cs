namespace LearningPlatform.Application.Notification.Dispatch;

/// <summary>
/// The dispatcher's values (G1 S2 approved 2026-12-03; G1 S3 approved 2026-12-03; backend-architecture.md §8.1.10,
/// §8.1.11). Only <see cref="RetryBaseDelay"/> and <see cref="RetryMaxDelay"/> come from configuration
/// (<c>Notification:Dispatch</c>, D-S3-3), and only within the approved G1-4 limits; every other value is the approved
/// fixed value, and <see cref="MaxAttempts"/> is a constant (D-S3-3a). Tests replace the registered instance to use short
/// timeouts; <see cref="Validate"/> still enforces the G1-4 retry limits on every instance.
/// </summary>
/// <param name="Lease">How long a claim is held; set and compared with the database clock (R-1).</param>
/// <param name="ProviderTimeout">How long the dispatcher waits for the provider before treating the send as failed.</param>
/// <param name="MinimumLeaseBeforeSend">
/// The lease that must remain (measured on the monotonic clock from just before the claim) before the provider is called:
/// at least the provider timeout plus the result write plus a safety margin.
/// </param>
/// <param name="ResultWriteTimeout">The budget of every outcome write; its token is never linked to the shutdown token.</param>
/// <param name="RetryBaseDelay">
/// The backoff base after a provider failure or timeout (G1-4: 1 minute; configurable from 1 minute to 1 hour).
/// </param>
/// <param name="RetryMaxDelay">
/// The backoff cap (G1-4: 1 hour; configurable from <paramref name="RetryBaseDelay"/> to 1 hour).
/// </param>
/// <param name="KeyUnavailableHold">How long a message is held after <c>KeyUnavailable</c> or an unknown outcome.</param>
/// <param name="MaxMessagesPerCycle">Messages claimed and processed per cycle, one after another.</param>
/// <param name="BatchSize">Rows changed per cycle by the expiry sweep and by the attempt-limit statement.</param>
public sealed record OutboxDispatchSettings(
    TimeSpan Lease,
    TimeSpan ProviderTimeout,
    TimeSpan MinimumLeaseBeforeSend,
    TimeSpan ResultWriteTimeout,
    TimeSpan RetryBaseDelay,
    TimeSpan RetryMaxDelay,
    TimeSpan KeyUnavailableHold,
    int MaxMessagesPerCycle,
    int BatchSize)
{
    /// <summary>The approved maximum of delivery attempts (G1-4; fixed, never configurable, D-S3-3a).</summary>
    public const int MaxAttempts = 8;

    /// <summary>The lowest retry delay G1-4 allows (its approved base).</summary>
    public static readonly TimeSpan MinimumRetryDelay = TimeSpan.FromMinutes(1);

    /// <summary>The highest retry delay G1-4 allows (its approved cap).</summary>
    public static readonly TimeSpan MaximumRetryDelay = TimeSpan.FromHours(1);

    /// <summary>
    /// The approved values: 5 min lease, 60 s provider, 2 min before sending, 30 s result write, backoff from 1 min to
    /// 1 h, 5 min hold, 10 per cycle (and <see cref="MaxAttempts"/>, 8).
    /// </summary>
    public static OutboxDispatchSettings Default { get; } = new(
        Lease: TimeSpan.FromMinutes(5),
        ProviderTimeout: TimeSpan.FromSeconds(60),
        MinimumLeaseBeforeSend: TimeSpan.FromMinutes(2),
        ResultWriteTimeout: TimeSpan.FromSeconds(30),
        RetryBaseDelay: MinimumRetryDelay,
        RetryMaxDelay: MaximumRetryDelay,
        KeyUnavailableHold: TimeSpan.FromMinutes(5),
        MaxMessagesPerCycle: 10,
        BatchSize: 100);

    /// <summary>
    /// Throws unless the values are consistent: the time left before sending covers the provider timeout and the result
    /// write, and fits in the lease; and the retry delays stay within G1-4 (1 minute &lt;= base &lt;= cap &lt;= 1 hour).
    /// </summary>
    public void Validate()
    {
        if (ProviderTimeout <= TimeSpan.Zero || ResultWriteTimeout <= TimeSpan.Zero || KeyUnavailableHold <= TimeSpan.Zero
            || MaxMessagesPerCycle < 1 || BatchSize < 1)
        {
            throw new InvalidOperationException("The outbox dispatch settings must all be positive.");
        }

        if (MinimumLeaseBeforeSend < ProviderTimeout + ResultWriteTimeout || Lease < MinimumLeaseBeforeSend)
        {
            throw new InvalidOperationException(
                "The outbox dispatch settings must satisfy provider timeout + result write <= minimum lease before sending <= lease.");
        }

        if (RetryBaseDelay < MinimumRetryDelay || RetryMaxDelay < RetryBaseDelay || RetryMaxDelay > MaximumRetryDelay)
        {
            throw new InvalidOperationException(
                "The outbox retry delays must satisfy 1 minute <= base <= maximum <= 1 hour (G1-4).");
        }
    }
}

/// <summary>Why a dispatch cycle stopped before it ran out of due messages or reached its per-cycle limit.</summary>
public enum OutboxDispatchStop
{
    /// <summary>The cycle ended normally.</summary>
    None,

    /// <summary>Email delivery is disabled; nothing was claimed, or the claim was released with its attempt given back.</summary>
    DeliveryDisabled,

    /// <summary>The key ring could not be used; the message was released with its attempt given back.</summary>
    KeyRingUnavailable,

    /// <summary>The cycle was cancelled (shutdown).</summary>
    Cancelled,

    /// <summary>Too little of the lease was left to call the provider; the message was released with its attempt given back.</summary>
    InsufficientLease,

    /// <summary>A step before the provider call, or an outcome write, failed; the lease recovers the message.</summary>
    Failure,
}

/// <summary>What one dispatch cycle did (counts only: no id, address, token or payload).</summary>
/// <param name="Swept">Messages expired by the sweep.</param>
/// <param name="Exhausted">Messages dead-lettered by the attempt-limit statement.</param>
/// <param name="Claimed">Messages claimed (including takeovers).</param>
/// <param name="Sent">Messages the provider accepted and that were marked Sent.</param>
/// <param name="Released">Messages released to Pending (retry, hold or a stop).</param>
/// <param name="Cancelled">Messages cancelled because the token is no longer current or the account no longer qualifies.</param>
/// <param name="Expired">Claimed messages found expired (payload or clock) and closed as Expired.</param>
/// <param name="DeadLettered">Claimed messages dead-lettered (an <c>Invalid</c> payload, or the last attempt failing).</param>
/// <param name="Fenced">Outcome writes that changed nothing: the claim was no longer this worker's.</param>
/// <param name="Stop">Why the cycle stopped early, if it did.</param>
public sealed record OutboxDispatchCycleResult(
    int Swept,
    int Exhausted,
    int Claimed,
    int Sent,
    int Released,
    int Cancelled,
    int Expired,
    int DeadLettered,
    int Fenced,
    OutboxDispatchStop Stop);
