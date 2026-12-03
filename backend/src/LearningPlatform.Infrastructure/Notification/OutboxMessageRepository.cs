using LearningPlatform.Application.Notification;
using LearningPlatform.Domain.Notification;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Notification;

/// <summary>
/// <see cref="IOutboxMessageRepository"/> as explicit SQL statements in the caller's transaction (G1 Email Outbox, S1; the
/// cancellation of active messages G1 S2).
/// Every method checks for that transaction first, so outside <c>ITransactionRunner</c> no statement is ever started
/// (a started statement would commit on its own before a later check could refuse it).
/// </summary>
internal sealed class OutboxMessageRepository(AppDbContext db) : IOutboxMessageRepository
{
    public Task<int> CancelActiveAsync(
        Guid recipientUserId, OutboxMessageKind kind, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        RequireTransaction();

        // Decision A: Pending and Claimed are the active states. Clearing claim_id fences off a dispatcher still working
        // on a cancelled claim (its every later statement requires status = 'Claimed' AND claim_id = its claim).
        return db.Database.ExecuteSqlAsync(
            $"""
            UPDATE notification.outbox_messages
            SET status = 'Cancelled', protected_payload = NULL, lease_until = NULL, claim_id = NULL,
                status_changed_at = GREATEST({at}, created_at)
            WHERE recipient_user_id = {recipientUserId} AND kind = {kind.ToString()} AND status IN ('Pending', 'Claimed')
            """, cancellationToken);
    }

    public async Task AddAsync(OutboxMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        RequireTransaction();
        if (message.Status != OutboxMessageStatus.Pending || message.LeaseUntil is not null || message.ClaimId is not null
            || message.ProtectedPayload is null)
        {
            throw new InvalidOperationException("Only a new pending message with a payload, no lease and no claim can be inserted.");
        }

        var rows = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO notification.outbox_messages
                (id, kind, recipient_user_id, protected_payload, status, created_at, expires_at, status_changed_at,
                 next_attempt_at, attempts, lease_until, claim_id)
            VALUES ({message.Id}, {message.Kind.ToString()}, {message.RecipientUserId}, {message.ProtectedPayload},
                    {message.Status.ToString()}, {message.CreatedAt}, {message.ExpiresAt}, {message.StatusChangedAt},
                    {message.NextAttemptAt}, {message.Attempts}, NULL, NULL)
            """, cancellationToken);
        if (rows != 1)
        {
            throw new InvalidOperationException($"Inserting an outbox message changed {rows} rows instead of one.");
        }
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Outbox writes must run inside ITransactionRunner.");
        }
    }
}
