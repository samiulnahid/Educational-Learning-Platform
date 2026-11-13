using System.Text;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Authentication.Login;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.TwoFactor.Verify;

/// <summary>
/// Complete a SuperAdmin sign-in with a TOTP code or a recovery code (<c>POST /api/v1/auth/2fa/verify</c>, S2.5).
/// <paramref name="ChallengeToken"/> is the <c>lp_2fa</c> cookie; <paramref name="PresentedSessionId"/> and
/// <paramref name="PresentedRefreshToken"/> identify the browser's previous session (ended on success, as at sign-in).
/// <see cref="ToString"/> hides the secrets.
/// </summary>
public sealed record VerifyTwoFactorCommand(
    string? ChallengeToken,
    string? Code,
    string? RecoveryCode,
    Guid? PresentedSessionId,
    string? PresentedRefreshToken)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("ChallengeToken = ").Append(ChallengeToken is null ? "(none)" : "[redacted]")
            .Append(", Code = ").Append(Code is null ? "(none)" : "[redacted]")
            .Append(", RecoveryCode = ").Append(RecoveryCode is null ? "(none)" : "[redacted]")
            .Append(", PresentedSessionId = ").Append(PresentedSessionId);
        return true;
    }
}

/// <summary>
/// <c>POST /api/v1/auth/2fa/verify</c> (security-zone §2d). One transaction with an explicit outcome, user row first:
/// <list type="number">
/// <item>Consume the <c>verify</c> challenge atomically (single use, S2.5-3). The account must still sign in, not be
/// locked out, be a SuperAdmin with 2FA enabled, and keep the security stamp of the password check; otherwise
/// <c>400 auth.two_factor_challenge_invalid</c> (sign in again).</item>
/// <item>A TOTP code is accepted once, within ±1 time step (S2.5-4, S2.5-5); a recovery code is consumed atomically
/// (S2.5-10). A rejected code counts toward lockout (S2.5-6) and is <c>400 auth.two_factor_invalid</c> with a fresh
/// challenge of the same expiry; the attempt that locks the account ends the flow instead.</item>
/// <item>Success: clear the failure count, end the browser's previous session, after a recovery code also every other
/// session of the user (S2.5-10), create the session with <c>mfa_verified</c> and its refresh token, and audit
/// <c>auth.sign_in</c> (and <c>auth.recovery_code_used</c>).</item>
/// </list>
/// </summary>
public sealed class VerifyTwoFactorHandler(
    ITransactionRunner transactions,
    ITwoFactorChallengeStore challenges,
    ITwoFactorAccountService accounts,
    ISessionStore sessions,
    IAuditLog auditLog,
    IRequestContext requestContext,
    TimeProvider timeProvider,
    AuthenticationSettings settings)
{
    public async Task<TwoFactorStep<LoginSucceeded>> HandleAsync(VerifyTwoFactorCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var useRecoveryCode = string.IsNullOrWhiteSpace(command.Code);

        return await transactions.ExecuteWithOutcomeAsync<TwoFactorStep<LoginSucceeded>>(async ct =>
        {
            var challenge = await challenges.ConsumeAsync(command.ChallengeToken, TwoFactorChallengePurpose.Verify, ct);
            if (challenge is null)
            {
                return TransactionOutcome<TwoFactorStep<LoginSucceeded>>.Rollback(TwoFactorStep<LoginSucceeded>.Failure(TwoFactorRules.ChallengeInvalid));
            }

            var account = await accounts.LockAsync(challenge.UserId, ct);
            if (!TwoFactorRules.MayContinue(account, challenge, requireEnabled: true, timeProvider.GetUtcNow()))
            {
                // The consumed challenge stays consumed.
                TwoFactorRules.RecordUnavailable(auditLog, challenge.UserId, TwoFactorAuditEvents.Steps.Verify);
                return TransactionOutcome<TwoFactorStep<LoginSucceeded>>.Commit(TwoFactorStep<LoginSucceeded>.Failure(TwoFactorRules.ChallengeInvalid));
            }

            int? remainingCodes = null;
            string? failure = null;
            var secretUnavailable = false;
            if (useRecoveryCode)
            {
                remainingCodes = await accounts.ConsumeRecoveryCodeAsync(account!.Id, command.RecoveryCode ?? string.Empty, ct);
                failure = remainingCodes is null ? TwoFactorAuditEvents.Reasons.InvalidRecoveryCode : null;
            }
            else
            {
                var verification = await accounts.VerifyCodeAsync(account!.Id, command.Code!, ct);
                secretUnavailable = verification == TotpVerification.SecretUnavailable;
                failure = verification switch
                {
                    TotpVerification.Accepted => null,
                    TotpVerification.Replayed => TwoFactorAuditEvents.Reasons.ReplayedCode,
                    TotpVerification.SecretUnavailable => TwoFactorAuditEvents.Reasons.SecretUnavailable,
                    _ => TwoFactorAuditEvents.Reasons.InvalidCode,
                };
            }

            if (failure is not null)
            {
                // L3: an undecryptable secret fails closed but is no wrong code: not counted, so a recovery code (with
                // the rotated challenge) or the break-glass reset still works.
                var lockedOutNow = false;
                if (secretUnavailable)
                {
                    TwoFactorRules.RecordSecretUnavailable(auditLog, account.Id, TwoFactorAuditEvents.Steps.Verify);
                }
                else
                {
                    lockedOutNow = await TwoFactorRules.RecordFailureAsync(
                        accounts, auditLog, account, TwoFactorAuditEvents.Steps.Verify, failure, authenticatedCaller: false, ct);
                }

                // L1: the replacement keeps the original absolute expiry; with too little of it left, the flow ends.
                if (lockedOutNow || !TwoFactorRules.CanRotate(challenge.ExpiresAt, timeProvider.GetUtcNow()))
                {
                    return TransactionOutcome<TwoFactorStep<LoginSucceeded>>.Commit(TwoFactorStep<LoginSucceeded>.Failure(TwoFactorRules.ChallengeInvalid));
                }

                var retry = await challenges.IssueAsync(account.Id, TwoFactorChallengePurpose.Verify, challenge.ExpiresAt, null, ct);
                return TransactionOutcome<TwoFactorStep<LoginSucceeded>>.Commit(TwoFactorStep<LoginSucceeded>.Failure(TwoFactorRules.CodeInvalid, retry));
            }

            // H1, M1: only now, after the second factor, is the failure count cleared and the sign-in recorded.
            await accounts.ResetFailedAttemptsAsync(account.Id, ct);
            await accounts.RecordSignInAsync(account.Id, ct);
            var revoked = useRecoveryCode
                // S2.5-10: after a recovery code, no other session of the user survives (the browser's included).
                ? await sessions.RevokeAllForUserAsync(account.Id, SessionRevocationReasons.RecoveryCodeUsed, ct)
                : (await RevokePresentedSessionsAsync(command, ct)).Count;

            var expiresAt = timeProvider.GetUtcNow().Add(settings.RefreshTokenLifetime);
            var sessionId = await sessions.CreateAsync(
                new NewSession(account.Id, expiresAt, requestContext.IpAddress, requestContext.UserAgent, MfaVerified: true), ct);
            var refreshToken = await sessions.AddRefreshTokenAsync(sessionId, expiresAt, ct);

            auditLog.Record(new AuditEvent(AuthAuditEvents.SignedIn, AuditOutcome.Success)
            {
                ActorUserId = account.Id,
                ActorRole = account.Role,
                EntityType = "user",
                EntityId = account.Id.ToString(),
                Metadata = new Dictionary<string, object?>
                {
                    ["sessionId"] = sessionId,
                    ["method"] = useRecoveryCode ? TwoFactorAuditEvents.MethodRecoveryCode : TwoFactorAuditEvents.MethodTotp,
                    ["replacedSessions"] = revoked,
                },
            });
            if (useRecoveryCode)
            {
                auditLog.Record(new AuditEvent(TwoFactorAuditEvents.RecoveryCodeUsed, AuditOutcome.Success)
                {
                    ActorUserId = account.Id,
                    ActorRole = account.Role,
                    EntityType = "user",
                    EntityId = account.Id.ToString(),
                    Metadata = new Dictionary<string, object?> { ["remainingCodes"] = remainingCodes, ["revokedSessions"] = revoked },
                });
            }

            var signedIn = new LoginSucceeded(TwoFactorRules.ToSignedInUser(account), sessionId, refreshToken, expiresAt);
            return TransactionOutcome<TwoFactorStep<LoginSucceeded>>.Commit(TwoFactorStep<LoginSucceeded>.Success(signedIn));
        }, cancellationToken);
    }

    /// <summary>The browser's previous sessions (as at sign-in), locked in the database's id order (S1.8).</summary>
    private async Task<IReadOnlyList<SessionOwner>> RevokePresentedSessionsAsync(VerifyTwoFactorCommand command, CancellationToken cancellationToken)
    {
        var presented = new HashSet<Guid>();
        if (command.PresentedSessionId is { } sessionId)
        {
            presented.Add(sessionId);
        }

        if (await sessions.FindSessionByRefreshTokenAsync(command.PresentedRefreshToken, cancellationToken) is { } fromRefreshToken)
        {
            presented.Add(fromRefreshToken.SessionId);
        }

        return await sessions.RevokeManyAsync(presented, LoginHandler.ReplacedReason, cancellationToken);
    }
}
