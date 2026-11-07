using LearningPlatform.Application.Identity.Me.Sessions;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Identity.Sessions;

/// <summary>
/// <see cref="ISessionReadQueries"/>: a no-tracking projection of the user's active sessions, so the security-stamp
/// hash, refresh tokens and second-factor state are never read. Uses the partial index on active sessions per user.
/// </summary>
internal sealed class SessionReadQueries(AppDbContext db) : ISessionReadQueries
{
    public async Task<IReadOnlyList<ActiveSession>> ListActiveAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        await db.Set<Session>().AsNoTracking()
            .Where(session => session.UserId == userId && session.RevokedAt == null && session.ExpiresAt > now)
            .OrderByDescending(session => session.LastSeenAt)
            .ThenByDescending(session => session.CreatedAt)
            .ThenBy(session => session.Id)
            .Select(session => new ActiveSession(
                session.Id,
                session.CreatedAt,
                session.LastSeenAt,
                session.ExpiresAt,
                session.IpAddress,
                session.UserAgent))
            .ToListAsync(cancellationToken);
}
