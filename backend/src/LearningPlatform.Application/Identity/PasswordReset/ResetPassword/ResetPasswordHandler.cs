using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.PasswordReset.ResetPassword;

/// <summary>
/// Reset password with a token (S1.4d, security-zone §5.4). One transaction with an explicit outcome:
/// <list type="number">
/// <item>Consume the token atomically (password-reset purpose only; the user's row is locked first).</item>
/// <item>Re-check that the account is still eligible.</item>
/// <item>Replace the password through Identity (policy, hash, new security stamp, lockout cleared).</item>
/// <item>Revoke every active session and refresh-token family (<c>password_reset</c>).</item>
/// <item>Audit <c>auth.password_reset_completed</c>, then commit everything together.</item>
/// </list>
/// Failures:
/// <list type="bullet">
/// <item>Unusable token (unknown, malformed, expired, used, superseded, other purpose): nothing changes, nothing
/// is audited.</item>
/// <item>Account no longer eligible: the consumption is committed (the token is used up for good) together with
/// <c>auth.password_reset_failed</c> (user id, eligibility reason); nothing else changes.</item>
/// <item>Password rejected by Identity's policy: the whole transaction rolls back, including the consumption, so
/// the user can retry with the same link.</item>
/// </list>
/// Both token failures are the same <c>400 auth.token_invalid</c>, so the response never reveals eligibility.
/// </summary>
public sealed class ResetPasswordHandler(
    ITransactionRunner transactions,
    IAccountTokenStore tokens,
    IUserAccountService accounts,
    ISessionStore sessions,
    IAuditLog auditLog,
    TimeProvider timeProvider)
{
    /// <summary>The new password does not meet the policy; the API reports it on the <c>newPassword</c> field.</summary>
    public static readonly Error PasswordRejected =
        Error.Validation(ErrorCodes.ValidationFailed, "The new password does not meet the password policy.");

    public static readonly Error TokenInvalid =
        Error.Validation(AuthErrorCodes.TokenInvalid, "The link is invalid or has expired. Request a new one.");

    public async Task<Result> HandleAsync(string token, string newPassword, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(newPassword))
        {
            return TokenInvalid;
        }

        return await transactions.ExecuteWithOutcomeAsync<Result>(async ct =>
        {
            var userId = await tokens.ConsumeAsync(token, AccountTokenPurpose.PasswordReset, ct);
            if (userId is not { } id)
            {
                return TransactionOutcome<Result>.Rollback(TokenInvalid);
            }

            var account = await accounts.LockForPasswordResetAsync(id, ct);
            if (PasswordResetEligibility.Check(account, timeProvider.GetUtcNow()) is { } reason)
            {
                // Approved S1.4d review: the token is used up for good (committed), so it cannot start working
                // again if the account becomes eligible later. Nothing else has been staged at this point; the
                // answer is the same generic one as for any unusable token.
                auditLog.Record(new AuditEvent(AuthAuditEvents.PasswordResetFailed, AuditOutcome.Failure)
                {
                    EntityType = "user",
                    EntityId = id.ToString(),
                    Metadata = new Dictionary<string, object?> { ["reason"] = reason },
                });
                return TransactionOutcome<Result>.Commit(TokenInvalid);
            }

            var changed = await accounts.ResetPasswordAsync(id, newPassword, ct);
            if (changed.IsFailure)
            {
                // Rolls back the token consumption too: the user can retry with the same link.
                return TransactionOutcome<Result>.Rollback(
                    changed.Error!.Code == IdentityErrorCodes.PasswordRejected ? PasswordRejected : changed.Error);
            }

            var revoked = await sessions.RevokeAllForUserAsync(id, SessionRevocationReasons.PasswordReset, ct);
            auditLog.Record(new AuditEvent(AuthAuditEvents.PasswordResetCompleted, AuditOutcome.Success)
            {
                ActorUserId = id,
                EntityType = "user",
                EntityId = id.ToString(),
                Metadata = new Dictionary<string, object?> { ["revokedSessions"] = revoked },
            });

            return TransactionOutcome<Result>.Commit(Result.Success());
        }, cancellationToken);
    }
}
