using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Users.RevokeSessions;

/// <summary>
/// <c>POST /api/v1/users/{id}/sessions/revoke</c> (S1.6b). The endpoint requires <c>sessions.manage</c>; the handler
/// applies the shared target rules (<see cref="ManagedAccountGuard"/>: SuperAdmin visibility, not your own account,
/// not a SuperAdmin). One transaction with an explicit outcome, user row first: lock the target's row, revoke every
/// active session of the user and consume every unused refresh token (<c>revoked_by_admin</c>), and audit
/// <c>identity.user_sessions_revoked</c> with the count (also when it is zero). The account's status, security stamp
/// and account tokens are not touched. Every refusal rolls back.
/// </summary>
public sealed class RevokeUserSessionsHandler(
    ITransactionRunner transactions,
    IUserAccountService accounts,
    ISessionStore sessions,
    IAuditLog auditLog,
    ICurrentUser currentUser)
{
    public const string AuditAction = "identity.user_sessions_revoked";

    public async Task<Result<RevokedSessionsResponse>> HandleAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (ManagedAccountGuard.CheckCaller(currentUser, userId) is { } refused)
        {
            return refused;
        }

        return await transactions.ExecuteWithOutcomeAsync<Result<RevokedSessionsResponse>>(async ct =>
        {
            var target = await ManagedAccountGuard.LockTargetAsync(accounts, userId, ct);
            if (target.IsFailure)
            {
                return TransactionOutcome<Result<RevokedSessionsResponse>>.Rollback(target.Error!);
            }

            var revoked = await sessions.RevokeAllForUserAsync(target.Value.Id, SessionRevocationReasons.RevokedByAdmin, ct);
            auditLog.Record(new AuditEvent(AuditAction, AuditOutcome.Success)
            {
                ActorRole = currentUser.Role,
                EntityType = "user",
                EntityId = target.Value.Id.ToString(),
                Metadata = new Dictionary<string, object?> { ["revokedSessions"] = revoked },
            });
            return TransactionOutcome<Result<RevokedSessionsResponse>>.Commit(new RevokedSessionsResponse(revoked));
        }, cancellationToken);
    }
}
