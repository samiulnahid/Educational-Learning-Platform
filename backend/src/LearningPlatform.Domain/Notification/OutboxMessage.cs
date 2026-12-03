using LearningPlatform.Domain.Common;

namespace LearningPlatform.Domain.Notification;

/// <summary>
/// One email waiting in the transactional outbox (G1 Email Outbox, S1; backend-architecture.md §8.1). It holds no
/// recipient address and no plaintext token: only the recipient's user id (looked up at dispatch) and the account token
/// protected by a purpose-bound Data Protection envelope. Rows are written by explicit SQL in Infrastructure inside the
/// caller's transaction; this type validates the values and is the mapped row.
/// </summary>
public sealed class OutboxMessage : Entity
{
    /// <summary>The largest protected payload the table accepts (the measured payload is far smaller).</summary>
    public const int MaxProtectedPayloadLength = 512;

    private OutboxMessage()
    {
    }

    private OutboxMessage(
        OutboxMessageKind kind, Guid recipientUserId, byte[] protectedPayload, DateTimeOffset createdAt, DateTimeOffset expiresAt)
    {
        Kind = kind;
        RecipientUserId = recipientUserId;
        ProtectedPayload = protectedPayload;
        Status = OutboxMessageStatus.Pending;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        StatusChangedAt = createdAt;
        NextAttemptAt = createdAt;
        Attempts = 0;
        LeaseUntil = null;
        ClaimId = null;
    }

    public OutboxMessageKind Kind { get; private set; }

    /// <summary>The recipient; their address and name are read at dispatch, never stored here.</summary>
    public Guid RecipientUserId { get; private set; }

    /// <summary>The protected account token; <c>null</c> once purged.</summary>
    public byte[]? ProtectedPayload { get; private set; }

    public OutboxMessageStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The token's expiry; no attempt is made after it.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>The time of the last status change (the creation time until the first change).</summary>
    public DateTimeOffset StatusChangedAt { get; private set; }

    /// <summary>When the message is next due (the creation time initially; moved by the dispatcher's retry and hold).</summary>
    public DateTimeOffset NextAttemptAt { get; private set; }

    /// <summary>
    /// Claims that reached, or may have reached, the provider (G1 S2, M-4): counted at each claim and given back by every
    /// outcome decided before the provider call. 0 initially.
    /// </summary>
    public int Attempts { get; private set; }

    /// <summary>
    /// The end of the current claim's lease, set from the database clock (G1 S2, R-1); set only while
    /// <see cref="OutboxMessageStatus.Claimed"/>.
    /// </summary>
    public DateTimeOffset? LeaseUntil { get; private set; }

    /// <summary>
    /// The fencing id of the current claim (G1 S2, M-3): a new random id for every claim, set only while
    /// <see cref="OutboxMessageStatus.Claimed"/>. Every change to a claimed message must match it, so a worker whose claim
    /// was taken over, cancelled, swept or finished changes nothing.
    /// </summary>
    public Guid? ClaimId { get; private set; }

    /// <summary>Optimistic concurrency token: PostgreSQL's <c>xmin</c>.</summary>
    public uint Version { get; private set; }

    /// <summary>
    /// A new <see cref="OutboxMessageStatus.Pending"/> account-token email, due at once. The payload must already be
    /// protected; the values are checked, never echoed in exception messages.
    /// </summary>
    public static OutboxMessage ForAccountToken(
        OutboxMessageKind kind, Guid recipientUserId, byte[] protectedPayload, DateTimeOffset createdAt, DateTimeOffset expiresAt)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), "Unknown outbox message kind.");
        }

        if (recipientUserId == Guid.Empty)
        {
            throw new ArgumentException("A recipient is required.", nameof(recipientUserId));
        }

        ArgumentNullException.ThrowIfNull(protectedPayload);
        if (protectedPayload.Length is 0 or > MaxProtectedPayloadLength)
        {
            throw new ArgumentException("The protected payload is empty or too large.", nameof(protectedPayload));
        }

        if (expiresAt <= createdAt)
        {
            throw new ArgumentException("The message must expire after it is created.", nameof(expiresAt));
        }

        return new OutboxMessage(kind, recipientUserId, protectedPayload, createdAt, expiresAt);
    }
}
