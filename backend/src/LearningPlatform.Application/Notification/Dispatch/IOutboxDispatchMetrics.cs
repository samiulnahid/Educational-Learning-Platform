using LearningPlatform.Domain.Notification;

namespace LearningPlatform.Application.Notification.Dispatch;

/// <summary>
/// In-process metric hooks of the dispatcher (G1 S3, D-S3-4; G1-16). Every dimension is a fixed, low-cardinality value
/// (a kind, an outcome, a result, a classification or a stop reason): never an id, an address, a token, a payload or
/// exception text. The dispatcher calls these only after a decision or a completed write, outside every transaction,
/// and isolates every call, so a failing implementation or listener never changes what the dispatcher does. Gauges that
/// need the database are slice S4; alerts and monitoring integration are OB-55.
/// </summary>
public interface IOutboxDispatchMetrics
{
    /// <summary>A cycle ended, normally or for <paramref name="stop"/>.</summary>
    void CycleCompleted(OutboxDispatchStop stop);

    /// <summary>The expiry sweep and the attempt-limit statement of a cycle changed these many messages.</summary>
    void BatchesCompleted(int expired, int deadLetteredAtLimit);

    /// <summary>A message was claimed: due, or taken over after its lease ran out.</summary>
    void MessageClaimed(OutboxMessageKind kind, bool takeover);

    /// <summary>The payload could not be opened.</summary>
    void PayloadUnprotectFailed(OutboxPayloadFailure failure);

    /// <summary>The provider call ended (or was abandoned at the timeout) after <paramref name="duration"/>.</summary>
    void ProviderCalled(OutboxMessageKind kind, OutboxProviderResult result, TimeSpan duration);

    /// <summary>A retry was scheduled after this full-jitter delay (not recorded for a parked retry).</summary>
    void RetryScheduled(OutboxMessageKind kind, TimeSpan delay);

    /// <summary>The outcome of a claimed message, after its write.</summary>
    void OutcomeRecorded(OutboxMessageKind kind, OutboxDispatchOutcome outcome);
}

/// <summary>How a claimed message ended in this cycle (a metric dimension).</summary>
public enum OutboxDispatchOutcome
{
    Sent,
    RetryScheduled,
    RetryParked,
    Held,
    Released,
    Cancelled,
    Expired,
    DeadLetteredInvalid,
    DeadLetteredAttempts,
    Fenced,
    WriteFailed,
}

/// <summary>How a provider call ended (a metric dimension).</summary>
public enum OutboxProviderResult
{
    Accepted,
    Failed,
    TimedOut,
    NotSubmitted,
}

/// <summary>Why a payload could not be opened (a metric dimension; the classification of §8.1.9).</summary>
public enum OutboxPayloadFailure
{
    KeyRingUnavailable,
    KeyUnavailable,
    Invalid,
    Unknown,
}
