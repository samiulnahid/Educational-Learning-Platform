namespace LearningPlatform.Domain.Notification;

/// <summary>
/// What an outbox message delivers (G1 Email Outbox, S1). Only account-token emails exist; email verification is added
/// with registration (R). Stored as text.
/// </summary>
public enum OutboxMessageKind
{
    PasswordReset,
    Invitation,
}

/// <summary>
/// The approved message lifecycle (backend-architecture.md §8.1.2, §8.1.10). S1 creates <see cref="Pending"/> messages
/// and cancels superseded ones (S2: <see cref="Pending"/> and <see cref="Claimed"/>, the active states, of which a
/// recipient has at most one per kind). S2 claims, sends, releases, cancels, expires and dead-letters (an
/// <c>Invalid</c> payload and the fixed maximum of 8 attempts); backoff, configurable limits and alerts are S3, re-drive
/// S6. Stored as text.
/// </summary>
public enum OutboxMessageStatus
{
    /// <summary>Waiting for its next attempt; always has a protected payload.</summary>
    Pending,

    /// <summary>Held by one dispatcher under a lease; always has a protected payload, a lease and a claim id.</summary>
    Claimed,

    /// <summary>The provider confirmed acceptance; the payload is purged.</summary>
    Sent,

    /// <summary>Automatic processing stopped; the payload is kept only while a re-drive is still possible.</summary>
    DeadLettered,

    /// <summary>Superseded, no longer valid or cancelled; the payload is purged.</summary>
    Cancelled,

    /// <summary>The token or message expired; the payload is purged.</summary>
    Expired,
}
