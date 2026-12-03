using System.Diagnostics.Metrics;
using LearningPlatform.Application.Notification.Dispatch;
using LearningPlatform.Domain.Notification;

namespace LearningPlatform.Infrastructure.Notification;

/// <summary>
/// <see cref="IOutboxDispatchMetrics"/> on the meter <c>LearningPlatform.Notification.Outbox</c> (G1 S3, D-S3-4): counters
/// and histograms only, in process, with no exporter (monitoring integration and alerts are OB-55). Every tag value comes
/// from a fixed mapping of an enum, so no id, address, token, payload or exception text can become a tag.
/// </summary>
internal sealed class OutboxDispatchMetrics : IOutboxDispatchMetrics
{
    public const string MeterName = "LearningPlatform.Notification.Outbox";

    private readonly Counter<long> _cycles;
    private readonly Counter<long> _swept;
    private readonly Counter<long> _deadLetteredAtLimit;
    private readonly Counter<long> _claimed;
    private readonly Counter<long> _unprotectFailures;
    private readonly Counter<long> _providerAttempts;
    private readonly Histogram<double> _providerDuration;
    private readonly Histogram<double> _retryDelay;
    private readonly Counter<long> _outcomes;

    public OutboxDispatchMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        _cycles = meter.CreateCounter<long>("learning_platform.outbox.dispatch.cycles", "{cycle}", "Dispatch cycles by stop reason.");
        _swept = meter.CreateCounter<long>("learning_platform.outbox.sweep.expired", "{message}", "Messages expired by the sweep.");
        _deadLetteredAtLimit = meter.CreateCounter<long>(
            "learning_platform.outbox.attempt_limit.dead_lettered", "{message}", "Messages dead-lettered by the attempt-limit statement.");
        _claimed = meter.CreateCounter<long>("learning_platform.outbox.messages.claimed", "{message}", "Claims, due or taken over.");
        _unprotectFailures = meter.CreateCounter<long>(
            "learning_platform.outbox.payload.unprotect_failures", "{message}", "Payloads that could not be opened, by classification.");
        _providerAttempts = meter.CreateCounter<long>("learning_platform.outbox.provider.attempts", "{attempt}", "Provider calls by result.");
        _providerDuration = meter.CreateHistogram<double>("learning_platform.outbox.provider.duration", "s", "Provider call duration.");
        _retryDelay = meter.CreateHistogram<double>("learning_platform.outbox.retry.delay", "s", "Full-jitter retry delays scheduled.");
        _outcomes = meter.CreateCounter<long>("learning_platform.outbox.messages.outcomes", "{message}", "Claimed-message outcomes.");
    }

    public void CycleCompleted(OutboxDispatchStop stop) => _cycles.Add(1, new KeyValuePair<string, object?>("stop", Tag(stop)));

    public void BatchesCompleted(int expired, int deadLetteredAtLimit)
    {
        _swept.Add(expired);
        _deadLetteredAtLimit.Add(deadLetteredAtLimit);
    }

    public void MessageClaimed(OutboxMessageKind kind, bool takeover) =>
        _claimed.Add(1, Kind(kind), new KeyValuePair<string, object?>("claim", takeover ? "takeover" : "due"));

    public void PayloadUnprotectFailed(OutboxPayloadFailure failure) =>
        _unprotectFailures.Add(1, new KeyValuePair<string, object?>("failure", Tag(failure)));

    public void ProviderCalled(OutboxMessageKind kind, OutboxProviderResult result, TimeSpan duration)
    {
        var tags = new[] { Kind(kind), new KeyValuePair<string, object?>("result", Tag(result)) };
        _providerAttempts.Add(1, tags);
        _providerDuration.Record(duration.TotalSeconds, tags);
    }

    public void RetryScheduled(OutboxMessageKind kind, TimeSpan delay) => _retryDelay.Record(delay.TotalSeconds, Kind(kind));

    public void OutcomeRecorded(OutboxMessageKind kind, OutboxDispatchOutcome outcome) =>
        _outcomes.Add(1, Kind(kind), new KeyValuePair<string, object?>("outcome", Tag(outcome)));

    private static KeyValuePair<string, object?> Kind(OutboxMessageKind kind) =>
        new("kind", kind switch
        {
            OutboxMessageKind.PasswordReset => "password_reset",
            OutboxMessageKind.Invitation => "invitation",
            _ => "other",
        });

    private static string Tag(OutboxDispatchStop stop) => stop switch
    {
        OutboxDispatchStop.None => "none",
        OutboxDispatchStop.DeliveryDisabled => "delivery_disabled",
        OutboxDispatchStop.KeyRingUnavailable => "key_ring_unavailable",
        OutboxDispatchStop.Cancelled => "cancelled",
        OutboxDispatchStop.InsufficientLease => "insufficient_lease",
        OutboxDispatchStop.Failure => "failure",
        _ => "other",
    };

    private static string Tag(OutboxPayloadFailure failure) => failure switch
    {
        OutboxPayloadFailure.KeyRingUnavailable => "key_ring_unavailable",
        OutboxPayloadFailure.KeyUnavailable => "key_unavailable",
        OutboxPayloadFailure.Invalid => "invalid",
        _ => "unknown",
    };

    private static string Tag(OutboxProviderResult result) => result switch
    {
        OutboxProviderResult.Accepted => "accepted",
        OutboxProviderResult.Failed => "failed",
        OutboxProviderResult.TimedOut => "timed_out",
        OutboxProviderResult.NotSubmitted => "not_submitted",
        _ => "other",
    };

    private static string Tag(OutboxDispatchOutcome outcome) => outcome switch
    {
        OutboxDispatchOutcome.Sent => "sent",
        OutboxDispatchOutcome.RetryScheduled => "retry_scheduled",
        OutboxDispatchOutcome.RetryParked => "retry_parked",
        OutboxDispatchOutcome.Held => "held",
        OutboxDispatchOutcome.Released => "released",
        OutboxDispatchOutcome.Cancelled => "cancelled",
        OutboxDispatchOutcome.Expired => "expired",
        OutboxDispatchOutcome.DeadLetteredInvalid => "dead_lettered_invalid",
        OutboxDispatchOutcome.DeadLetteredAttempts => "dead_lettered_attempts",
        OutboxDispatchOutcome.Fenced => "fenced",
        OutboxDispatchOutcome.WriteFailed => "write_failed",
        _ => "other",
    };
}
