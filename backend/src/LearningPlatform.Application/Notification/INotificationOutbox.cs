using System.Text;
using LearningPlatform.Domain.Notification;

namespace LearningPlatform.Application.Notification;

/// <summary>
/// The transactional email outbox (G1 Email Outbox, S1; backend-architecture.md §8.1). A business use case enqueues an
/// account-token email inside its own <c>ITransactionRunner</c> transaction, so the message exists exactly when the
/// token does. No email flow uses it yet (moving the flows is slice S5).
/// </summary>
public interface INotificationOutbox
{
    /// <summary>
    /// Stores the email as <see cref="OutboxMessageStatus.Pending"/> in the caller's transaction, after locking the
    /// recipient's user row and cancelling (and purging) any earlier pending email of the same kind for them, so the
    /// newest token's email wins. Only the token, protected, is stored. Throws <see cref="InvalidOperationException"/>
    /// outside a transaction (before any SQL runs) or when the recipient does not exist.
    /// </summary>
    Task EnqueueAccountTokenEmailAsync(AccountTokenEmail email, CancellationToken cancellationToken = default);
}

/// <summary>
/// An account-token email to enqueue. <see cref="Token"/> is the raw one-time token; <see cref="ToString"/> never
/// shows it.
/// </summary>
public sealed record AccountTokenEmail(OutboxMessageKind Kind, Guid RecipientUserId, string Token, DateTimeOffset TokenExpiresAt)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Kind = ").Append(Kind)
            .Append(", RecipientUserId = ").Append(RecipientUserId)
            .Append(", Token = [redacted], TokenExpiresAt = ").Append(TokenExpiresAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        return true;
    }
}
