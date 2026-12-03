using LearningPlatform.Application.Notification;
using LearningPlatform.Domain.Notification;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Notification;

/// <summary>
/// <see cref="IOutboxDispatchRepository"/> as explicit, parameterised SQL in the caller's transaction (G1 S2;
/// backend-architecture.md §8.1.10). Under PostgreSQL's READ COMMITTED:
/// <list type="bullet">
/// <item>The batch statements pick their rows with <c>FOR UPDATE SKIP LOCKED</c> and repeat the whole condition in the
/// outer <c>UPDATE</c>, so a row changed meanwhile is re-checked against its latest version and never changed twice.</item>
/// <item>Leases are set and compared only with <c>clock_timestamp()</c>, the database clock (R-1); the application clock
/// (<c>now</c>) is used for <c>expires_at</c>, <c>next_attempt_at</c> and <c>status_changed_at</c>, as in S1.</item>
/// <item>Every change to a claimed message is fenced by <c>status = 'Claimed' AND claim_id = @claim</c>.</item>
/// </list>
/// Every method checks for the transaction first, so outside <c>ITransactionRunner</c> no statement is ever started.
/// </summary>
internal sealed class OutboxDispatchRepository(AppDbContext db) : IOutboxDispatchRepository
{
    public Task<int> ExpireDueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        // A live lease is never swept: its worker finishes, or the lease runs out and a later sweep expires it.
        return db.Database.ExecuteSqlAsync(
            $"""
            UPDATE notification.outbox_messages
            SET status = 'Expired', protected_payload = NULL, lease_until = NULL, claim_id = NULL,
                status_changed_at = GREATEST({now}, created_at)
            WHERE id IN (
                    SELECT id FROM notification.outbox_messages
                    WHERE status IN ('Pending', 'Claimed', 'DeadLettered') AND expires_at <= {now}
                      AND (status <> 'Claimed' OR lease_until < clock_timestamp())
                    ORDER BY expires_at, id
                    LIMIT {limit}
                    FOR UPDATE SKIP LOCKED)
              AND status IN ('Pending', 'Claimed', 'DeadLettered') AND expires_at <= {now}
              AND (status <> 'Claimed' OR lease_until < clock_timestamp())
            """, cancellationToken);
    }

    public Task<int> DeadLetterExhaustedAsync(int maxAttempts, DateTimeOffset now, int limit, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxAttempts);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        // Decision B: a crash during the last attempt (Claimed, lease run out) or a Pending safety net. The payload stays
        // until the sweep; no provider call is made.
        return db.Database.ExecuteSqlAsync(
            $"""
            UPDATE notification.outbox_messages
            SET status = 'DeadLettered', lease_until = NULL, claim_id = NULL,
                status_changed_at = GREATEST({now}, created_at)
            WHERE id IN (
                    SELECT id FROM notification.outbox_messages
                    WHERE status IN ('Pending', 'Claimed') AND attempts >= {maxAttempts} AND expires_at > {now}
                      AND (status = 'Pending' OR lease_until < clock_timestamp())
                    ORDER BY id
                    LIMIT {limit}
                    FOR UPDATE SKIP LOCKED)
              AND status IN ('Pending', 'Claimed') AND attempts >= {maxAttempts} AND expires_at > {now}
              AND (status = 'Pending' OR lease_until < clock_timestamp())
            """, cancellationToken);
    }

    public async Task<ClaimedOutboxMessage?> ClaimNextAsync(
        DateTimeOffset now, TimeSpan lease, int maxAttempts, IReadOnlyCollection<Guid> excludedMessageIds,
        CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lease, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxAttempts);
        ArgumentNullException.ThrowIfNull(excludedMessageIds);

        // G1 S3 (D-S3-1): the messages this cycle already claimed are never claimed again in it ("<> ALL" of an empty
        // array is true, so an empty list excludes nothing).
        var excluded = excludedMessageIds.ToArray();

        // Takeover first: a Claimed message whose lease ran out (its worker crashed or stalled). It stays Claimed under a
        // new claim id, so it never passes through Pending (no collision with a newer message is possible anyway: the
        // active-message index allows one per recipient and kind).
        var claimId = Guid.NewGuid();
        var rows = await db.Database.SqlQuery<ClaimRow>(
            $"""
            WITH candidate AS (
                SELECT id FROM notification.outbox_messages
                WHERE status = 'Claimed' AND lease_until < clock_timestamp() AND expires_at > {now} AND attempts < {maxAttempts}
                  AND id <> ALL({excluded})
                ORDER BY lease_until, id
                LIMIT 1
                FOR UPDATE SKIP LOCKED)
            UPDATE notification.outbox_messages AS m
            SET claim_id = {claimId}, lease_until = clock_timestamp() + {lease}, attempts = m.attempts + 1
            FROM candidate
            WHERE m.id = candidate.id
              AND m.status = 'Claimed' AND m.lease_until < clock_timestamp() AND m.expires_at > {now} AND m.attempts < {maxAttempts}
              AND m.id <> ALL({excluded})
            RETURNING m.id, m.claim_id, m.kind, m.recipient_user_id, m.protected_payload, m.expires_at, m.attempts
            """).ToListAsync(cancellationToken);
        var takeover = rows.Count > 0;

        if (rows.Count == 0)
        {
            rows = await db.Database.SqlQuery<ClaimRow>(
                $"""
                WITH candidate AS (
                    SELECT id FROM notification.outbox_messages
                    WHERE status = 'Pending' AND next_attempt_at <= {now} AND expires_at > {now} AND attempts < {maxAttempts}
                      AND id <> ALL({excluded})
                    ORDER BY next_attempt_at, id
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED)
                UPDATE notification.outbox_messages AS m
                SET status = 'Claimed', claim_id = {claimId}, lease_until = clock_timestamp() + {lease},
                    attempts = m.attempts + 1, status_changed_at = GREATEST({now}, m.created_at)
                FROM candidate
                WHERE m.id = candidate.id
                  AND m.status = 'Pending' AND m.next_attempt_at <= {now} AND m.expires_at > {now} AND m.attempts < {maxAttempts}
                  AND m.id <> ALL({excluded})
                RETURNING m.id, m.claim_id, m.kind, m.recipient_user_id, m.protected_payload, m.expires_at, m.attempts
                """).ToListAsync(cancellationToken);
        }

        if (rows.Count == 0)
        {
            return null;
        }

        var row = rows.Count == 1 ? rows[0] : throw new InvalidOperationException($"A claim changed {rows.Count} rows instead of one.");
        if (row.ClaimId != claimId || row.ProtectedPayload is null)
        {
            throw new InvalidOperationException("A claim returned a row that does not match it.");
        }

        return new ClaimedOutboxMessage(
            new OutboxClaim(row.Id, claimId),
            Enum.Parse<OutboxMessageKind>(row.Kind),
            row.RecipientUserId,
            row.ProtectedPayload,
            row.ExpiresAt,
            row.Attempts,
            takeover);
    }

    public Task<bool> MarkSentAsync(OutboxClaim claim, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        return OneRowAsync(db.Database.ExecuteSqlAsync(
            $"""
            UPDATE notification.outbox_messages
            SET status = 'Sent', protected_payload = NULL, lease_until = NULL, claim_id = NULL,
                status_changed_at = GREATEST({now}, created_at)
            WHERE id = {claim.MessageId} AND status = 'Claimed' AND claim_id = {claim.ClaimId}
            """, cancellationToken));
    }

    public Task<bool> CloseAsync(OutboxClaim claim, OutboxMessageStatus status, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        if (status is not (OutboxMessageStatus.Cancelled or OutboxMessageStatus.Expired))
        {
            throw new ArgumentOutOfRangeException(nameof(status), status, "Only Cancelled or Expired closes a claim.");
        }

        return OneRowAsync(db.Database.ExecuteSqlAsync(
            $"""
            UPDATE notification.outbox_messages
            SET status = {status.ToString()}, protected_payload = NULL, lease_until = NULL, claim_id = NULL,
                attempts = GREATEST(attempts - 1, 0), status_changed_at = GREATEST({now}, created_at)
            WHERE id = {claim.MessageId} AND status = 'Claimed' AND claim_id = {claim.ClaimId}
            """, cancellationToken));
    }

    public Task<bool> DeadLetterAsync(OutboxClaim claim, bool giveBackAttempt, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var giveBack = giveBackAttempt ? 1 : 0;
        return OneRowAsync(db.Database.ExecuteSqlAsync(
            $"""
            UPDATE notification.outbox_messages
            SET status = 'DeadLettered', lease_until = NULL, claim_id = NULL,
                attempts = GREATEST(attempts - {giveBack}, 0), status_changed_at = GREATEST({now}, created_at)
            WHERE id = {claim.MessageId} AND status = 'Claimed' AND claim_id = {claim.ClaimId}
            """, cancellationToken));
    }

    public Task<bool> ReleaseAsync(
        OutboxClaim claim, bool giveBackAttempt, DateTimeOffset? nextAttemptAt, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var giveBack = giveBackAttempt ? 1 : 0;
        var released = nextAttemptAt is { } next
            ? db.Database.ExecuteSqlAsync(
                $"""
                UPDATE notification.outbox_messages
                SET status = 'Pending', lease_until = NULL, claim_id = NULL, attempts = GREATEST(attempts - {giveBack}, 0),
                    next_attempt_at = GREATEST({next}, created_at), status_changed_at = GREATEST({now}, created_at)
                WHERE id = {claim.MessageId} AND status = 'Claimed' AND claim_id = {claim.ClaimId}
                """, cancellationToken)
            : db.Database.ExecuteSqlAsync(
                $"""
                UPDATE notification.outbox_messages
                SET status = 'Pending', lease_until = NULL, claim_id = NULL, attempts = GREATEST(attempts - {giveBack}, 0),
                    status_changed_at = GREATEST({now}, created_at)
                WHERE id = {claim.MessageId} AND status = 'Claimed' AND claim_id = {claim.ClaimId}
                """, cancellationToken);
        return OneRowAsync(released);
    }

    private static async Task<bool> OneRowAsync(Task<int> statement)
    {
        var rows = await statement;
        return rows switch
        {
            0 => false,
            1 => true,
            _ => throw new InvalidOperationException($"A fenced outbox update changed {rows} rows instead of at most one."),
        };
    }

    public async Task<OutboxBacklog> ReadBacklogAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        RequireTransaction();

        // One aggregate row even when the table is empty; counts and one timestamp only.
        var row = await db.Database.SqlQuery<BacklogRow>(
            $"""
            SELECT clock_timestamp() AS database_now,
                   count(*) FILTER (WHERE next_attempt_at <= {now}) AS due,
                   count(*) FILTER (WHERE next_attempt_at > {now}) AS scheduled,
                   min(next_attempt_at) FILTER (WHERE next_attempt_at <= {now}) AS oldest_due_at
            FROM notification.outbox_messages
            WHERE status = 'Pending' AND expires_at > {now}
            """).SingleAsync(cancellationToken);
        return new OutboxBacklog(row.Due, row.Scheduled, row.OldestDueAt, row.DatabaseNow);
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Outbox dispatch statements must run inside ITransactionRunner.");
        }
    }

    /// <summary>The columns use the snake_case naming convention of the model.</summary>
    private sealed class ClaimRow
    {
        public Guid Id { get; init; }

        public Guid ClaimId { get; init; }

        public string Kind { get; init; } = string.Empty;

        public Guid RecipientUserId { get; init; }

        public byte[]? ProtectedPayload { get; init; }

        public DateTimeOffset ExpiresAt { get; init; }

        public int Attempts { get; init; }
    }

    /// <summary>The backlog read's single row (snake_case columns, as above).</summary>
    private sealed class BacklogRow
    {
        public DateTimeOffset DatabaseNow { get; init; }

        public long Due { get; init; }

        public long Scheduled { get; init; }

        public DateTimeOffset? OldestDueAt { get; init; }
    }
}
