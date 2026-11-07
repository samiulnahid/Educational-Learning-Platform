using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Me.Sessions;

/// <summary>Read-only session queries for the signed-in user's own sessions (S1.6a).</summary>
public interface ISessionReadQueries
{
    /// <summary>
    /// The user's active sessions (not revoked, not expired at <paramref name="now"/>), most recently seen first.
    /// Only safe fields are read: never the stamp hash, refresh tokens or second-factor state.
    /// </summary>
    Task<IReadOnlyList<ActiveSession>> ListActiveAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken = default);
}

/// <summary>The safe fields of an active session.</summary>
public sealed record ActiveSession(
    Guid Id,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastSeenAt,
    DateTimeOffset ExpiresAt,
    string? IpAddress,
    string? UserAgent);

/// <summary>Errors of the session self-service endpoints.</summary>
public static class MySessionErrors
{
    public static readonly Error NotSignedIn = Error.Unauthorized(ErrorCodes.Unauthenticated, "Sign in to continue.");

    public static readonly Error NotFound = Error.NotFound(AuthErrorCodes.SessionNotFound, "The session was not found.");
}

/// <summary>
/// <c>GET /api/v1/me/sessions</c> (S1.6a): the caller's active sessions, most recently seen first, the current one
/// marked. Always the session's own user, never an id from the client. Not audited (reads are not).
/// </summary>
public sealed class ListMySessionsHandler(ISessionReadQueries queries, ICurrentUser currentUser, TimeProvider timeProvider)
{
    public async Task<Result<IReadOnlyList<SessionResponse>>> HandleAsync(CancellationToken cancellationToken = default)
    {
        if (currentUser is not { UserId: { } userId, SessionId: { } sessionId })
        {
            return MySessionErrors.NotSignedIn;
        }

        var sessions = await queries.ListActiveAsync(userId, timeProvider.GetUtcNow(), cancellationToken);
        return sessions
            .Select(session => new SessionResponse(
                session.Id, session.CreatedAt, session.LastSeenAt, session.ExpiresAt, session.IpAddress, session.UserAgent, session.Id == sessionId))
            .ToList();
    }
}

/// <summary>
/// <c>DELETE /api/v1/me/sessions/{id}</c> (S1.6a): ends one of the caller's own active sessions (reason
/// <c>revoked_by_user</c>) and its refresh-token family, with <c>auth.session_revoked</c> in the same transaction.
/// Ownership is checked under the session row lock: another user's session, an unknown id or an inactive session
/// is the same <c>404 auth.session_not_found</c> and changes nothing. Ending the current session is a sign-out
/// (the API clears the cookies); the result says whether it was the current one.
/// </summary>
public sealed class RevokeMySessionHandler(ITransactionRunner transactions, ISessionStore sessions, IAuditLog auditLog, ICurrentUser currentUser)
{
    public async Task<Result<bool>> HandleAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        if (currentUser is not { UserId: { } userId, SessionId: { } currentSessionId })
        {
            return MySessionErrors.NotSignedIn;
        }

        var isCurrent = sessionId == currentSessionId;
        return await transactions.ExecuteWithOutcomeAsync<Result<bool>>(async ct =>
        {
            if (!await sessions.RevokeOwnedAsync(userId, sessionId, SessionRevocationReasons.RevokedByUser, ct))
            {
                return TransactionOutcome<Result<bool>>.Rollback(MySessionErrors.NotFound);
            }

            auditLog.Record(new AuditEvent(AuthAuditEvents.SessionRevoked, AuditOutcome.Success)
            {
                EntityType = "user",
                EntityId = userId.ToString(),
                Metadata = new Dictionary<string, object?> { ["sessionId"] = sessionId, ["current"] = isCurrent },
            });
            return TransactionOutcome<Result<bool>>.Commit(isCurrent);
        }, cancellationToken);
    }
}

/// <summary>
/// <c>POST /api/v1/me/sessions/revoke-others</c> (S1.6a): ends every other active session of the caller
/// (reason <c>revoked_by_user</c>) and their refresh-token families; the current session stays. One transaction
/// with <c>auth.other_sessions_revoked</c> (recorded also when there was nothing to revoke).
/// </summary>
public sealed class RevokeOtherSessionsHandler(ITransactionRunner transactions, ISessionStore sessions, IAuditLog auditLog, ICurrentUser currentUser)
{
    public async Task<Result<RevokedSessionsResponse>> HandleAsync(CancellationToken cancellationToken = default)
    {
        if (currentUser is not { UserId: { } userId, SessionId: { } currentSessionId })
        {
            return MySessionErrors.NotSignedIn;
        }

        var revoked = await transactions.ExecuteAsync(async ct =>
        {
            var count = await sessions.RevokeOthersAsync(userId, currentSessionId, SessionRevocationReasons.RevokedByUser, ct);
            auditLog.Record(new AuditEvent(AuthAuditEvents.OtherSessionsRevoked, AuditOutcome.Success)
            {
                EntityType = "user",
                EntityId = userId.ToString(),
                Metadata = new Dictionary<string, object?> { ["keptSessionId"] = currentSessionId, ["revokedSessions"] = count },
            });
            return count;
        }, cancellationToken);

        return new RevokedSessionsResponse(revoked);
    }
}
