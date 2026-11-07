using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Identity.Sessions;

/// <summary>
/// A session and its refresh tokens (the token family). Lock order everywhere: the session row first,
/// then its tokens, so concurrent refresh, replay and logout requests serialize and never deadlock.
/// </summary>
internal static class SessionFamily
{
    /// <summary>Locks the session row until the end of the current transaction, then loads it (tracked).</summary>
    public static async Task<Session?> LockAsync(AppDbContext db, Guid sessionId, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Session changes must run inside ITransactionRunner, so the row lock lasts until the commit.");
        }

        await db.Database.ExecuteSqlAsync($"SELECT id FROM identity.sessions WHERE id = {sessionId} FOR UPDATE", cancellationToken);
        return await db.Set<Session>().SingleOrDefaultAsync(s => s.Id == sessionId, cancellationToken);
    }

    /// <summary>
    /// Revokes the (locked) session and consumes every remaining refresh token of the family. Returns
    /// <c>false</c> when the session was already revoked.
    /// </summary>
    public static async Task<bool> RevokeAsync(AppDbContext db, Session session, string reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!session.Revoke(now, reason))
        {
            return false;
        }

        await db.Database.ExecuteSqlAsync(
            $"UPDATE identity.refresh_tokens SET consumed_at = {now} WHERE session_id = {session.Id} AND consumed_at IS NULL",
            cancellationToken);
        return true;
    }
}
