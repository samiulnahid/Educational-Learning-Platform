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

    /// <summary>When the message is next due (the creation time initially; changed by later slices).</summary>
    public DateTimeOffset NextAttemptAt { get; private set; }

    /// <summary>Delivery attempts so far (0 initially; counted by later slices).</summary>
    public int Attempts { get; private set; }

    /// <summary>The end of the current claim's lease; set only while <see cref="OutboxMessageStatus.Claimed"/>.</summary>
    public DateTimeOffset? LeaseUntil { get; private set; }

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
