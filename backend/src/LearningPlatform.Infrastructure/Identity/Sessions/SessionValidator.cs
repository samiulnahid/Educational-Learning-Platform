using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Identity.Sessions;

/// <summary>
/// <see cref="ISessionValidator"/>: one indexed PostgreSQL query per authenticated request (session
/// primary key joined to its user), never cached (approved decision D-13). The session must belong to
/// the token's user, be neither revoked nor expired, and the user must be allowed access, not deleted,
/// still have the token's role and the security stamp recorded at sign-in (constant-time comparison).
/// </summary>
internal sealed class SessionValidator(AppDbContext db, TimeProvider timeProvider) : ISessionValidator
{
    public async Task<SessionValidation> ValidateAsync(
        Guid userId,
        Guid sessionId,
        string role,
        CancellationToken cancellationToken = default)
    {
        var row = await (
                from session in db.Set<Session>().AsNoTracking()
                join user in db.Users.AsNoTracking().IgnoreQueryFilters() on session.UserId equals user.Id
                where session.Id == sessionId
                select new
                {
                    session.UserId,
                    session.RevokedAt,
                    session.ExpiresAt,
                    session.SecurityStampHash,
                    user.SecurityStamp,
                    user.Status,
                    user.SuspendedUntil,
                    user.IsDeleted,
                    user.RoleId,
                    user.Email,
                    user.FullName,
                    user.PreferredLanguageCode,
                })
            .SingleOrDefaultAsync(cancellationToken);

        var now = timeProvider.GetUtcNow();
        if (row is null || row.UserId != userId)
        {
            return new SessionValidation(SessionValidationResult.NotFound);
        }

        if (row.RevokedAt is not null)
        {
            return new SessionValidation(SessionValidationResult.Revoked);
        }

        if (row.ExpiresAt <= now)
        {
            return new SessionValidation(SessionValidationResult.Expired);
        }

        if (row.IsDeleted || !AccountAccess.IsAllowed(row.Status, row.SuspendedUntil, now))
        {
            return new SessionValidation(SessionValidationResult.AccountInactive);
        }

        if (SystemRoles.All.SingleOrDefault(r => string.Equals(r.Name, role, StringComparison.Ordinal))?.Id != row.RoleId)
        {
            return new SessionValidation(SessionValidationResult.RoleChanged);
        }

        if (!SecurityStampHash.Matches(row.SecurityStampHash, row.SecurityStamp))
        {
            return new SessionValidation(SessionValidationResult.SecurityStampChanged);
        }

        return new SessionValidation(
            SessionValidationResult.Valid,
            new CurrentUserProfile(row.UserId, sessionId, role, row.Email!, row.FullName, row.PreferredLanguageCode));
    }
}
