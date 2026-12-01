using LearningPlatform.Domain.Notification;

namespace LearningPlatform.Application.Notification;

/// <summary>
/// The outbox writes of S1 (Decision I3: purpose-built, implemented in Infrastructure). Every method must run inside
/// <c>ITransactionRunner</c> and refuses, before any SQL, to run outside one.
/// </summary>
public interface IOutboxMessageRepository
{
    /// <summary>
    /// Cancels the recipient's <see cref="OutboxMessageStatus.Pending"/> message of <paramref name="kind"/>, if any, and
    /// purges its payload. Its <c>status_changed_at</c> is <paramref name="at"/>, but never earlier than the message's own
    /// <c>created_at</c> (another instance's clock may be ahead). Returns the number of messages cancelled (0 or 1).
    /// </summary>
    Task<int> CancelPendingAsync(Guid recipientUserId, OutboxMessageKind kind, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>Inserts a new message.</summary>
    Task AddAsync(OutboxMessage message, CancellationToken cancellationToken = default);
}
