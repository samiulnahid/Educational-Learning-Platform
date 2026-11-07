using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;

namespace LearningPlatform.Application.Identity.Authentication.Refresh;

/// <summary>
/// <c>POST /auth/refresh</c> (S1.3e): rotation, the reuse-grace answer and replay detection run in one
/// transaction with the <c>auth.refresh_token_reused</c> audit event, so a detected replay commits its
/// revocation and its audit event together. Successful refreshes are not audited (approved event list).
/// </summary>
public sealed class RefreshSessionHandler(ITransactionRunner transactions, ISessionRefreshService refresher, IAuditLog auditLog)
{
    public static readonly Error SessionInvalid =
        Error.Unauthorized(AuthErrorCodes.SessionInvalid, "The session is no longer valid. Sign in again.");

    public static readonly Error RefreshInProgress =
        Error.Conflict(AuthErrorCodes.RefreshInProgress, "The session was just refreshed by another request.");

    public async Task<Result<SessionRefreshResult>> HandleAsync(string? refreshToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(refreshToken))
        {
            return SessionInvalid;
        }

        var result = await transactions.ExecuteAsync(async token =>
        {
            var outcome = await refresher.RefreshAsync(refreshToken, token);
            if (outcome.Outcome == SessionRefreshOutcome.ReuseDetected)
            {
                auditLog.Record(new AuditEvent(AuthAuditEvents.RefreshTokenReused, AuditOutcome.Failure)
                {
                    EntityType = "user",
                    EntityId = outcome.UserId?.ToString(),
                    Metadata = new Dictionary<string, object?>
                    {
                        ["sessionId"] = outcome.SessionId,
                        ["reason"] = outcome.ReuseKind,
                    },
                });
            }

            return outcome;
        }, cancellationToken);

        return result.Outcome switch
        {
            SessionRefreshOutcome.Rotated => result,
            SessionRefreshOutcome.InProgress => RefreshInProgress,
            _ => SessionInvalid,
        };
    }
}
