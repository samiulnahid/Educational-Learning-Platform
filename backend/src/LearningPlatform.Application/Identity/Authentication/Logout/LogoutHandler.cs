using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Authentication.Logout;

/// <summary>
/// <c>POST /auth/logout</c> (S1.3e). Revokes only the caller's own session, identified by the caller's
/// cookies, never by a client-supplied id:
/// <list type="bullet">
/// <item>a valid access token's session (<see cref="ICurrentUser"/>), and</item>
/// <item>the refresh token's session, so logout works after the access token expired. When a valid access
/// token is present, the refresh token's session is revoked only if it belongs to the same user.</item>
/// </list>
/// Idempotent: nothing to revoke is not an error. <c>auth.sign_out</c> is written for each session actually
/// revoked, in the same transaction.
/// </summary>
public sealed class LogoutHandler(ITransactionRunner transactions, ISessionStore sessions, ICurrentUser currentUser, IAuditLog auditLog)
{
    /// <returns>The number of sessions revoked (0 when there was nothing to revoke).</returns>
    public Task<int> HandleAsync(string? refreshToken, CancellationToken cancellationToken = default) =>
        transactions.ExecuteAsync(async token =>
        {
            var candidates = new Dictionary<Guid, Guid>(); // session id -> user id
            if (currentUser is { SessionId: { } currentSession, UserId: { } currentUserId })
            {
                candidates[currentSession] = currentUserId;
            }

            if (await sessions.FindSessionByRefreshTokenAsync(refreshToken, token) is { } owner
                && (currentUser.UserId is null || currentUser.UserId == owner.UserId))
            {
                candidates[owner.SessionId] = owner.UserId;
            }

            // Locked in the database's id order (S1.8): the two can be different sessions, and ending them one at a time in
            // arbitrary order could deadlock with a concurrent revoke-others or other bulk revocation of the user.
            var revoked = await sessions.RevokeManyAsync(candidates.Keys, SessionRevocationReasons.Logout, token);
            foreach (var session in revoked)
            {
                // One event per session actually ended.
                auditLog.Record(new AuditEvent(AuthAuditEvents.SignedOut, AuditOutcome.Success)
                {
                    ActorUserId = session.UserId,
                    EntityType = "user",
                    EntityId = session.UserId.ToString(),
                    Metadata = new Dictionary<string, object?> { ["sessionId"] = session.SessionId },
                });
            }

            return revoked.Count;
        }, cancellationToken);
}
