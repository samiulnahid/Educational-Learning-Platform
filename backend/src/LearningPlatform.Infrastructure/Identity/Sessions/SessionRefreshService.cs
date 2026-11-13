using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Identity.Sessions;

/// <summary>
/// <see cref="ISessionRefreshService"/> over PostgreSQL (rules in the interface's documentation). The token
/// is consumed by one conditional statement after the session row is locked:
/// <c>UPDATE identity.refresh_tokens SET consumed_at = @now WHERE token_hash = @hash AND consumed_at IS NULL
/// AND expires_at &gt; @now</c>. All times come from <see cref="TimeProvider"/>. Nothing is cached.
/// </summary>
internal sealed class SessionRefreshService(AppDbContext db, TimeProvider timeProvider, AuthenticationSettings settings)
    : ISessionRefreshService
{
    public async Task<SessionRefreshResult> RefreshAsync(string? refreshToken, CancellationToken cancellationToken = default)
    {
        var hash = OpaqueToken.HashOf(refreshToken);
        if (hash is null)
        {
            return new SessionRefreshResult(SessionRefreshOutcome.Invalid);
        }

        var presented = await db.Set<RefreshToken>().AsNoTracking()
            .Where(token => token.TokenHash == hash)
            .Select(token => new { token.Id, token.SessionId })
            .SingleOrDefaultAsync(cancellationToken);
        if (presented is null)
        {
            return new SessionRefreshResult(SessionRefreshOutcome.Invalid);
        }

        // 1. Lock the session: concurrent requests for this family wait here until this transaction ends.
        var session = await SessionFamily.LockAsync(db, presented.SessionId, cancellationToken);
        if (session is null)
        {
            return new SessionRefreshResult(SessionRefreshOutcome.Invalid);
        }

        // 2. Consume atomically: exactly one request can change consumed_at from NULL.
        var now = timeProvider.GetUtcNow();
        var consumed = await db.Database.ExecuteSqlAsync(
            $"UPDATE identity.refresh_tokens SET consumed_at = {now} WHERE token_hash = {hash} AND consumed_at IS NULL AND expires_at > {now}",
            cancellationToken) == 1;

        return consumed
            ? await RotateAsync(session, presented.Id, now, cancellationToken)
            : await HandleNotConsumedAsync(session, presented.Id, now, cancellationToken);
    }

    private async Task<SessionRefreshResult> RotateAsync(Session session, Guid consumedTokenId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!session.IsActiveAt(now))
        {
            return new SessionRefreshResult(SessionRefreshOutcome.Invalid, session.UserId, session.Id);
        }

        var user = await db.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == session.UserId, cancellationToken);
        if (user.IsDeleted || !AccountAccess.IsAllowed(user.Status, user.SuspendedUntil, now))
        {
            await SessionFamily.RevokeAsync(db, session, SessionRevocationReasons.AccountInactive, now, cancellationToken);
            return new SessionRefreshResult(SessionRefreshOutcome.Invalid, user.Id, session.Id);
        }

        // The stamp recorded at sign-in is never replaced, so a stamp change cannot be "healed" by a refresh.
        if (!SecurityStampHash.Matches(session.SecurityStampHash, user.SecurityStamp))
        {
            await SessionFamily.RevokeAsync(db, session, SessionRevocationReasons.SecurityStampChanged, now, cancellationToken);
            return new SessionRefreshResult(SessionRefreshOutcome.Invalid, user.Id, session.Id);
        }

        // S2.5: a SuperAdmin session without a verified second factor (or with 2FA no longer enabled) is never extended.
        var role = SystemRoles.All.Single(r => r.Id == user.RoleId).Name;
        if (TwoFactorPolicy.IsRequiredFor(role) && (!session.MfaVerified || !user.TwoFactorEnabled))
        {
            await SessionFamily.RevokeAsync(db, session, SessionRevocationReasons.TwoFactorRequired, now, cancellationToken);
            return new SessionRefreshResult(SessionRefreshOutcome.Invalid, user.Id, session.Id);
        }

        var expiresAt = now.Add(settings.RefreshTokenLifetime);
        var (value, hash) = OpaqueToken.Create();
        var replacement = new RefreshToken(session.Id, hash, now, expiresAt);
        db.Set<RefreshToken>().Add(replacement);

        var consumedToken = await db.Set<RefreshToken>().SingleAsync(t => t.Id == consumedTokenId, cancellationToken);
        consumedToken.MarkReplacedBy(replacement.Id);
        session.Extend(expiresAt, now);

        return new SessionRefreshResult(
            SessionRefreshOutcome.Rotated, user.Id, session.Id, role, RefreshToken: value, ExpiresAt: expiresAt, MfaVerified: session.MfaVerified);
    }

    private async Task<SessionRefreshResult> HandleNotConsumedAsync(Session session, Guid tokenId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var token = await db.Set<RefreshToken>().AsNoTracking().SingleAsync(t => t.Id == tokenId, cancellationToken);

        // Never consumed but no longer valid: simply expired.
        if (token.ConsumedAt is not { } consumedAt)
        {
            return new SessionRefreshResult(SessionRefreshOutcome.Invalid, session.UserId, session.Id);
        }

        // Already revoked (an earlier replay, logout or revocation) or expired: nothing more to do.
        if (!session.IsActiveAt(now))
        {
            return new SessionRefreshResult(SessionRefreshOutcome.Invalid, session.UserId, session.Id);
        }

        // Within the grace period, and the immediate predecessor of the current unconsumed token: a parallel
        // request (another tab) has just rotated it. Nothing changes.
        var isImmediatePredecessor = token.ReplacedById is { } replacementId
            && await db.Set<RefreshToken>().AnyAsync(
                t => t.Id == replacementId && t.ConsumedAt == null && t.ExpiresAt > now,
                cancellationToken);
        if (isImmediatePredecessor && now - consumedAt <= settings.RefreshReuseGrace)
        {
            return new SessionRefreshResult(SessionRefreshOutcome.InProgress, session.UserId, session.Id);
        }

        // Replay: outside the grace period, or an older token. Revoke the whole family.
        await SessionFamily.RevokeAsync(db, session, SessionRevocationReasons.RefreshTokenReuse, now, cancellationToken);
        return new SessionRefreshResult(
            SessionRefreshOutcome.ReuseDetected,
            session.UserId,
            session.Id,
            ReuseKind: isImmediatePredecessor ? "outside_grace" : "older_token");
    }
}
