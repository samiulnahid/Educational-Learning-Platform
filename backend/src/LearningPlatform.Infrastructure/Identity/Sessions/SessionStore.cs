using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Identity.Sessions;

/// <summary>
/// <see cref="ISessionStore"/> over <see cref="AppDbContext"/>. Nothing is saved here; the caller's
/// transaction saves the session together with its audit event.
/// </summary>
internal sealed class SessionStore(AppDbContext db, TimeProvider timeProvider) : ISessionStore
{
    public async Task<Guid> CreateAsync(NewSession session, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        // FindAsync returns the tracked user when the same unit of work already loaded (and possibly
        // re-stamped) it, so the session records the stamp that will be committed.
        var user = await db.Users.FindAsync([session.UserId], cancellationToken)
            ?? throw new InvalidOperationException("A session can only be created for an existing user.");
        if (string.IsNullOrEmpty(user.SecurityStamp))
        {
            throw new InvalidOperationException("A session requires a user with a security stamp.");
        }

        var entity = new Session(
            user.Id,
            SecurityStampHash.Compute(user.SecurityStamp),
            timeProvider.GetUtcNow(),
            session.ExpiresAt,
            session.IpAddress,
            session.UserAgent,
            session.MfaVerified);
        db.Set<Session>().Add(entity);
        return entity.Id;
    }

    public async Task<bool> RevokeAsync(Guid sessionId, string reason, CancellationToken cancellationToken = default)
    {
        // Only an active session is revoked: an expired one has already ended, and a revoked one keeps its
        // first revocation.
        var now = timeProvider.GetUtcNow();
        var session = await SessionFamily.LockAsync(db, sessionId, cancellationToken);
        return session is not null && session.IsActiveAt(now) && await SessionFamily.RevokeAsync(db, session, reason, now, cancellationToken);
    }

    public async Task<IReadOnlyList<SessionOwner>> RevokeManyAsync(
        IReadOnlyCollection<Guid> sessionIds,
        string reason,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sessionIds);
        if (sessionIds.Count == 0)
        {
            return [];
        }

        // ORDER BY runs in PostgreSQL: the database's uuid order, the order of every bulk revocation. Sorting the ids
        // in .NET would not do: Guid's comparison differs from PostgreSQL's (found in S1.6d).
        var requested = sessionIds.Distinct().ToArray();
        var ordered = await db.Set<Session>()
            .Where(s => requested.Contains(s.Id))
            .OrderBy(s => s.Id)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);

        var now = timeProvider.GetUtcNow();
        var revoked = new List<SessionOwner>(ordered.Count);
        foreach (var sessionId in ordered)
        {
            // Same lock order as everywhere: session rows in id order, each before its tokens (SessionFamily).
            var session = await SessionFamily.LockAsync(db, sessionId, cancellationToken);
            if (session is not null && session.IsActiveAt(now) && await SessionFamily.RevokeAsync(db, session, reason, now, cancellationToken))
            {
                revoked.Add(new SessionOwner(session.Id, session.UserId));
            }
        }

        return revoked;
    }

    public async Task<int> RevokeAllForUserAsync(Guid userId, string reason, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var active = await db.Set<Session>()
            .Where(s => s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now)
            .OrderBy(s => s.Id)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);

        var revoked = 0;
        foreach (var sessionId in active)
        {
            // Same lock order as everywhere: session row, then its tokens (SessionFamily).
            var session = await SessionFamily.LockAsync(db, sessionId, cancellationToken);
            if (session is not null && session.IsActiveAt(now) && await SessionFamily.RevokeAsync(db, session, reason, now, cancellationToken))
            {
                revoked++;
            }
        }

        // Ended (expired) sessions may still hold unconsumed tokens; none of the user's tokens survives.
        await db.Database.ExecuteSqlAsync(
            $"UPDATE identity.refresh_tokens SET consumed_at = {now} WHERE consumed_at IS NULL AND session_id IN (SELECT id FROM identity.sessions WHERE user_id = {userId})",
            cancellationToken);
        return revoked;
    }

    public async Task<bool> RevokeOwnedAsync(Guid userId, Guid sessionId, string reason, CancellationToken cancellationToken = default)
    {
        // The session row lock serializes this with a refresh of the same session (lock order: session, then tokens).
        var now = timeProvider.GetUtcNow();
        var session = await SessionFamily.LockAsync(db, sessionId, cancellationToken);
        return session is not null
            && session.UserId == userId
            && session.IsActiveAt(now)
            && await SessionFamily.RevokeAsync(db, session, reason, now, cancellationToken);
    }

    public async Task<int> RevokeOthersAsync(Guid userId, Guid keepSessionId, string reason, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var others = await db.Set<Session>()
            .Where(s => s.UserId == userId && s.Id != keepSessionId && s.RevokedAt == null && s.ExpiresAt > now)
            .OrderBy(s => s.Id)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);

        var revoked = 0;
        foreach (var sessionId in others)
        {
            // Rows locked in id order, as in RevokeAllForUserAsync, so concurrent bulk revocations cannot deadlock.
            var session = await SessionFamily.LockAsync(db, sessionId, cancellationToken);
            if (session is not null && session.IsActiveAt(now) && await SessionFamily.RevokeAsync(db, session, reason, now, cancellationToken))
            {
                revoked++;
            }
        }

        return revoked;
    }

    public async Task<bool> LockActiveAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default)
    {
        // Lock the user's active sessions in id order (the order of RevokeOthersAsync and RevokeAllForUserAsync), not
        // the given one first: taking it out of order deadlocked with a concurrent revoke-others (S1.6d review).
        var now = timeProvider.GetUtcNow();
        var ids = await db.Set<Session>()
            .Where(s => s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now)
            .OrderBy(s => s.Id) // the database's uuid order, as in the other bulk revocations
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);
        if (!ids.Contains(sessionId))
        {
            return false;
        }

        Session? current = null;
        foreach (var id in ids)
        {
            var session = await SessionFamily.LockAsync(db, id, cancellationToken);
            if (id == sessionId)
            {
                current = session;
            }
        }

        return current is not null && current.UserId == userId && current.IsActiveAt(timeProvider.GetUtcNow());
    }

    public Task<string> AddRefreshTokenAsync(Guid sessionId, DateTimeOffset expiresAt, CancellationToken cancellationToken = default)
    {
        var (value, hash) = OpaqueToken.Create();
        db.Set<RefreshToken>().Add(new RefreshToken(sessionId, hash, timeProvider.GetUtcNow(), expiresAt));
        return Task.FromResult(value);
    }

    public async Task<SessionOwner?> FindSessionByRefreshTokenAsync(string? refreshToken, CancellationToken cancellationToken = default)
    {
        var hash = OpaqueToken.HashOf(refreshToken);
        if (hash is null)
        {
            return null;
        }

        return await (
                from token in db.Set<RefreshToken>().AsNoTracking()
                join session in db.Set<Session>().AsNoTracking() on token.SessionId equals session.Id
                where token.TokenHash == hash
                select new SessionOwner(session.Id, session.UserId))
            .SingleOrDefaultAsync(cancellationToken);
    }
}
