using LearningPlatform.Domain.Notification;

namespace LearningPlatform.Application.Notification;

/// <summary>
/// The outbox writes of the enqueue (Decision I3: purpose-built, implemented in Infrastructure). Every method must run
/// inside <c>ITransactionRunner</c> and refuses, before any SQL, to run outside one.
/// </summary>
public interface IOutboxMessageRepository
{
    /// <summary>
    /// Cancels the recipient's active (<see cref="OutboxMessageStatus.Pending"/> or <see cref="OutboxMessageStatus.Claimed"/>)
    /// message of <paramref name="kind"/>, if any (G1 S2, decision A): its payload is purged and a claim's lease and claim
    /// id are cleared, so a dispatcher still working on it changes nothing afterwards. <see cref="OutboxMessageStatus.DeadLettered"/>
    /// messages are left as they are. Its <c>status_changed_at</c> is <paramref name="at"/>, but never earlier than the
    /// message's own <c>created_at</c> (another instance's clock may be ahead). Returns the number cancelled (0 or 1).
    /// </summary>
    Task<int> CancelActiveAsync(Guid recipientUserId, OutboxMessageKind kind, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>Inserts a new message.</summary>
    Task AddAsync(OutboxMessage message, CancellationToken cancellationToken = default);
}

/// <summary>
/// The dispatcher's outbox statements (G1 S2; backend-architecture.md §8.1.10). Every method must run inside
/// <c>ITransactionRunner</c> and refuses, before any SQL, to run outside one. Leases are set and compared with the
/// database clock (R-1); <c>expires_at</c>, <c>next_attempt_at</c> and <c>status_changed_at</c> use the
/// <paramref name="now"/> of the application clock. Every change to a claimed message is fenced by
/// <c>status = 'Claimed' AND claim_id = @claim</c> and returns whether it changed the row: <c>false</c> means the claim is
/// no longer this worker's (taken over, cancelled by a newer enqueue, swept), and the caller must do nothing more.
/// </summary>
public interface IOutboxDispatchRepository
{
    /// <summary>
    /// The expiry sweep (M-2): up to <paramref name="limit"/> messages past <c>expires_at</c> that are Pending,
    /// DeadLettered, or Claimed with a lease that has run out (database clock) become Expired, with the payload, lease
    /// and claim id cleared. A live lease is never swept. Locked rows are skipped. Returns how many were expired.
    /// </summary>
    Task<int> ExpireDueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// The attempt limit (decision B): up to <paramref name="limit"/> unexpired messages with at least
    /// <paramref name="maxAttempts"/> attempts that are Pending, or Claimed with a lease that has run out (a crash during
    /// the last attempt), become DeadLettered without another provider call; the payload is kept until the sweep.
    /// </summary>
    Task<int> DeadLetterExhaustedAsync(int maxAttempts, DateTimeOffset now, int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// The backlog gauges' source (G1 S4a, D-S3-4): read-only, one statement, counts only. Unexpired Pending messages
    /// that are due at <paramref name="now"/> and those scheduled later (parked retries included), the earliest due time,
    /// and PostgreSQL's <c>clock_timestamp()</c> for the clock-skew measurement. No id, recipient or payload is read.
    /// </summary>
    Task<OutboxBacklog> ReadBacklogAsync(DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>
    /// Claims one message, or returns <c>null</c>: first a Claimed message whose lease has run out (takeover), else the
    /// earliest due Pending message; never one past <c>expires_at</c> or at <paramref name="maxAttempts"/>. The claim gets
    /// a new claim id, <c>lease_until = clock_timestamp() + lease</c> and one more attempt (M-4). Locked rows are skipped,
    /// and so is every message in <paramref name="excludedMessageIds"/>: the messages this cycle already claimed
    /// (G1 S3, D-S3-1), so a retry with a near-zero jittered delay waits at least for the next cycle.
    /// </summary>
    Task<ClaimedOutboxMessage?> ClaimNextAsync(
        DateTimeOffset now, TimeSpan lease, int maxAttempts, IReadOnlyCollection<Guid> excludedMessageIds,
        CancellationToken cancellationToken = default);

    /// <summary>Claimed → Sent: the payload, lease and claim id are cleared; the attempt is kept.</summary>
    Task<bool> MarkSentAsync(OutboxClaim claim, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>
    /// Claimed → Cancelled or Expired (<paramref name="status"/>; any other value throws): decided before the provider
    /// call, so the attempt is given back; the payload, lease and claim id are cleared.
    /// </summary>
    Task<bool> CloseAsync(OutboxClaim claim, OutboxMessageStatus status, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>
    /// Claimed → DeadLettered, keeping the payload until the sweep: an <c>Invalid</c> payload (attempt given back) or the
    /// last allowed attempt failing at the provider (attempt kept).
    /// </summary>
    Task<bool> DeadLetterAsync(OutboxClaim claim, bool giveBackAttempt, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>
    /// Claimed → Pending, keeping the payload; the lease and claim id are cleared. <paramref name="nextAttemptAt"/>
    /// <c>null</c> keeps the current due time (never earlier than <c>created_at</c>).
    /// </summary>
    Task<bool> ReleaseAsync(OutboxClaim claim, bool giveBackAttempt, DateTimeOffset? nextAttemptAt, DateTimeOffset now, CancellationToken cancellationToken = default);
}

/// <summary>
/// Counts for the backlog gauges (G1 S4a): unexpired Pending messages due now (<paramref name="Due"/>) and scheduled
/// later (<paramref name="Scheduled"/>), the earliest due time among the due ones (<c>null</c> when none) and
/// PostgreSQL's clock at the read. Holds no id, recipient or payload.
/// </summary>
public sealed record OutboxBacklog(long Due, long Scheduled, DateTimeOffset? OldestDueAt, DateTimeOffset DatabaseNow);

/// <summary>The fencing identity of one claim: the message and the claim id it was claimed with.</summary>
public readonly record struct OutboxClaim(Guid MessageId, Guid ClaimId);

/// <summary>
/// A message this worker has just claimed. The payload is the protected token (ciphertext); <see cref="ToString"/> shows
/// only the ids, the kind and the attempt, and equality is by reference.
/// </summary>
public sealed class ClaimedOutboxMessage(
    OutboxClaim claim,
    OutboxMessageKind kind,
    Guid recipientUserId,
    byte[] protectedPayload,
    DateTimeOffset expiresAt,
    int attempts,
    bool takeover = false)
{
    public OutboxClaim Claim { get; } = claim;

    public OutboxMessageKind Kind { get; } = kind;

    public Guid RecipientUserId { get; } = recipientUserId;

    public byte[] ProtectedPayload { get; } = protectedPayload;

    public DateTimeOffset ExpiresAt { get; } = expiresAt;

    /// <summary>The attempts including this claim's.</summary>
    public int Attempts { get; } = attempts;

    /// <summary>Whether the claim took the message over after an earlier claim's lease ran out (G1 S3 metrics).</summary>
    public bool Takeover { get; } = takeover;

    public override string ToString() =>
        $"ClaimedOutboxMessage {{ MessageId = {Claim.MessageId}, Kind = {Kind}, Attempts = {Attempts}, ProtectedPayload = [redacted] }}";
}
