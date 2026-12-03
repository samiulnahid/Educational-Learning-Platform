using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Domain.Notification;

namespace LearningPlatform.Application.Notification;

/// <summary>
/// <see cref="INotificationOutbox"/> (G1 Email Outbox, S1). In the caller's transaction: lock the recipient's account row
/// through Identity's <see cref="IAccountRowLock"/> (so two concurrent requests for the same recipient run one after the
/// other), then read the time (after the wait, so it is never earlier than a message committed while this request
/// waited), cancel and purge their earlier active
/// (Pending or Claimed, G1 S2 decision A) email of the same kind, and store the new one with only the protected token.
/// If the transaction rolls back, all of it does: an earlier valid email is never lost without its replacement.
/// </summary>
internal sealed class NotificationOutbox(
    IAccountRowLock accounts,
    IOutboxMessageRepository messages,
    IAccountTokenPayloadProtector protector,
    TimeProvider timeProvider) : INotificationOutbox
{
    public async Task EnqueueAccountTokenEmailAsync(AccountTokenEmail email, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);

        // The lock refuses outside a transaction before any SQL; locking first keeps the lock order of the
        // account-token flows (user row, then everything else).
        if (!await accounts.LockExistingAccountAsync(email.RecipientUserId, cancellationToken))
        {
            throw new InvalidOperationException("The recipient of an outbox message must be an existing account.");
        }

        // Read only after the lock: a request that waited must not use a time from before the message it supersedes.
        var now = timeProvider.GetUtcNow();

        var payload = protector.Protect(email.Kind, email.RecipientUserId, email.Token, email.TokenExpiresAt);
        var message = OutboxMessage.ForAccountToken(email.Kind, email.RecipientUserId, payload, now, email.TokenExpiresAt);

        await messages.CancelActiveAsync(email.RecipientUserId, email.Kind, now, cancellationToken);
        await messages.AddAsync(message, cancellationToken);
    }
}
