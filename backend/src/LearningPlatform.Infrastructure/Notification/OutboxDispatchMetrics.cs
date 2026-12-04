using System.Diagnostics.Metrics;
using LearningPlatform.Application.Notification.Dispatch;
using LearningPlatform.Domain.Notification;

namespace LearningPlatform.Infrastructure.Notification;

/// <summary>
/// <see cref="IOutboxDispatchMetrics"/> on the meter <c>LearningPlatform.Notification.Outbox</c> (G1 S3, D-S3-4): counters
/// and histograms, in process, with no exporter (monitoring integration and alerts are OB-55). Every tag value comes
/// from a fixed mapping of an enum, so no id, address, token, payload or exception text can become a tag.
/// <para>
/// G1 S4a adds observable gauges for the backlog, the oldest due message's age and the database clock skew. They read
/// only the last snapshot the dispatcher published once per cycle (<see cref="BacklogObserved"/>): reading a gauge never
/// queries the database. Before the first read, and after a failed read, the gauges report nothing.
/// </para>
/// <para>
/// G1 S4b-1 (owner decision D-10) adds <c>learning_platform.outbox.dispatch.last_success.age</c>: the time since the last
/// cycle that ended normally (<see cref="OutboxDispatchStop.None"/>), with no tags. Only <see cref="CycleCompleted"/> with
/// that stop sets it; every other stop (delivery disabled, key ring unavailable, cancelled, insufficient lease, failure)
/// and a cycle that throws leave it unchanged, so a stalled or failing dispatcher shows a growing age. Before the first
/// successful cycle it reports nothing. Reading it uses the application clock only and never queries the database.
/// </para>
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
    private readonly Counter<long> _backlogReadFailures;
    private readonly TimeProvider _timeProvider;
    private BacklogSnapshot? _backlog;
    private LastSuccess? _lastSuccess;

    public OutboxDispatchMetrics(IMeterFactory meterFactory, TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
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
        _backlogReadFailures = meter.CreateCounter<long>(
            "learning_platform.outbox.backlog.read_failures", "{cycle}", "Cycles whose backlog read failed.");
        meter.CreateObservableGauge(
            "learning_platform.outbox.backlog", ObserveBacklog, "{message}", "Unexpired Pending messages, due or scheduled later.");
        meter.CreateObservableGauge(
            "learning_platform.outbox.oldest_due.age", ObserveOldestDueAge, "s", "Age of the oldest due Pending message (0 when none).");
        meter.CreateObservableGauge(
            "learning_platform.outbox.database_clock_skew", ObserveClockSkew, "s",
            "Application clock minus PostgreSQL clock_timestamp(), measured once per cycle (no threshold).");
        meter.CreateObservableGauge(
            "learning_platform.outbox.dispatch.last_success.age", ObserveLastSuccessAge, "s",
            "Time since the last dispatch cycle that ended normally (nothing before the first one).");
    }

    public void CycleCompleted(OutboxDispatchStop stop)
    {
        _cycles.Add(1, new KeyValuePair<string, object?>("stop", Tag(stop)));
        if (stop == OutboxDispatchStop.None)
        {
            Volatile.Write(ref _lastSuccess, new LastSuccess(_timeProvider.GetTimestamp()));
        }
    }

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

    public void BacklogObserved(long due, long scheduled, TimeSpan oldestDueAge, TimeSpan databaseClockSkew) =>
        Volatile.Write(ref _backlog, new BacklogSnapshot(due, scheduled, oldestDueAge.TotalSeconds, databaseClockSkew.TotalSeconds));

    public void BacklogUnavailable()
    {
        Volatile.Write(ref _backlog, null);
        _backlogReadFailures.Add(1);
    }

    private IEnumerable<Measurement<long>> ObserveBacklog()
    {
        var snapshot = Volatile.Read(ref _backlog);
        return snapshot is null
            ? []
            : [new(snapshot.Due, new KeyValuePair<string, object?>("state", "due")),
               new(snapshot.Scheduled, new KeyValuePair<string, object?>("state", "scheduled"))];
    }

    private IEnumerable<Measurement<double>> ObserveOldestDueAge()
    {
        var snapshot = Volatile.Read(ref _backlog);
        return snapshot is null ? [] : [new(snapshot.OldestDueAgeSeconds)];
    }

    private IEnumerable<Measurement<double>> ObserveClockSkew()
    {
        var snapshot = Volatile.Read(ref _backlog);
        return snapshot is null ? [] : [new(snapshot.ClockSkewSeconds)];
    }

    private IEnumerable<Measurement<double>> ObserveLastSuccessAge()
    {
        var last = Volatile.Read(ref _lastSuccess);
        return last is null ? [] : [new(_timeProvider.GetElapsedTime(last.Timestamp).TotalSeconds)];
    }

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

    /// <summary>One cycle's backlog read, published whole so a gauge never mixes two cycles.</summary>
    private sealed record BacklogSnapshot(long Due, long Scheduled, double OldestDueAgeSeconds, double ClockSkewSeconds);

    /// <summary>The monotonic timestamp (<see cref="TimeProvider.GetTimestamp"/>) of the last normal cycle end.</summary>
    private sealed record LastSuccess(long Timestamp);
}
