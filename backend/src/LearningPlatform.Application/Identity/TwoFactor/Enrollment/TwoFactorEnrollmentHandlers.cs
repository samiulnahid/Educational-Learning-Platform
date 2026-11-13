using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.TwoFactor.Enrollment;

/// <summary>
/// <c>POST /api/v1/me/2fa/setup</c> (S2.5, security-zone §2d): the mandatory enrollment of a SuperAdmin without 2FA,
/// reached only through the <c>setup</c> challenge of a correct password (S2.5-2, S2.5-3), never a session. One
/// transaction: consume the challenge (user row locked first); the account must still sign in, not be locked out, be a
/// SuperAdmin without 2FA and keep its security stamp (otherwise <c>400 auth.two_factor_challenge_invalid</c>); generate
/// a new 160-bit secret, keep it encrypted (Data Protection) in the replacement <c>setup</c> challenge (same expiry), and
/// audit <c>auth.two_factor_setup_started</c>. The secret is returned in this answer only.
/// </summary>
public sealed class SetupTwoFactorHandler(
    ITransactionRunner transactions,
    ITwoFactorChallengeStore challenges,
    ITwoFactorAccountService accounts,
    IAuditLog auditLog,
    TimeProvider timeProvider)
{
    public async Task<TwoFactorStep<TwoFactorSetupResponse>> HandleAsync(string? challengeToken, CancellationToken cancellationToken = default) =>
        await transactions.ExecuteWithOutcomeAsync<TwoFactorStep<TwoFactorSetupResponse>>(async ct =>
        {
            var challenge = await challenges.ConsumeAsync(challengeToken, TwoFactorChallengePurpose.Setup, ct);
            if (challenge is null)
            {
                return TransactionOutcome<TwoFactorStep<TwoFactorSetupResponse>>.Rollback(TwoFactorStep<TwoFactorSetupResponse>.Failure(TwoFactorRules.ChallengeInvalid));
            }

            var account = await accounts.LockAsync(challenge.UserId, ct);
            if (!TwoFactorRules.MayContinue(account, challenge, requireEnabled: false, timeProvider.GetUtcNow()))
            {
                TwoFactorRules.RecordUnavailable(auditLog, challenge.UserId, TwoFactorAuditEvents.Steps.Setup);
                return TransactionOutcome<TwoFactorStep<TwoFactorSetupResponse>>.Commit(TwoFactorStep<TwoFactorSetupResponse>.Failure(TwoFactorRules.ChallengeInvalid));
            }

            // L1: the replacement keeps the original absolute expiry; with too little of it left, the flow ends here.
            if (!TwoFactorRules.CanRotate(challenge.ExpiresAt, timeProvider.GetUtcNow()))
            {
                auditLog.Record(new AuditEvent(TwoFactorAuditEvents.Failed, AuditOutcome.Failure)
                {
                    EntityType = "user",
                    EntityId = account!.Id.ToString(),
                    Metadata = new Dictionary<string, object?>
                    {
                        ["step"] = TwoFactorAuditEvents.Steps.Setup,
                        ["reason"] = TwoFactorAuditEvents.Reasons.ChallengeExpiring,
                    },
                });
                return TransactionOutcome<TwoFactorStep<TwoFactorSetupResponse>>.Commit(TwoFactorStep<TwoFactorSetupResponse>.Failure(TwoFactorRules.ChallengeInvalid));
            }

            var pending = accounts.CreatePendingSecret(account!.Email);
            var next = await challenges.IssueAsync(account.Id, TwoFactorChallengePurpose.Setup, challenge.ExpiresAt, pending.ProtectedSecret, ct);
            auditLog.Record(new AuditEvent(TwoFactorAuditEvents.SetupStarted, AuditOutcome.Success)
            {
                ActorUserId = account.Id,
                ActorRole = account.Role,
                EntityType = "user",
                EntityId = account.Id.ToString(),
            });

            return TransactionOutcome<TwoFactorStep<TwoFactorSetupResponse>>.Commit(
                TwoFactorStep<TwoFactorSetupResponse>.Success(new TwoFactorSetupResponse(pending.Secret, pending.OtpAuthUri, next.ExpiresAt), next));
        }, cancellationToken);
}

/// <summary>
/// <c>POST /api/v1/me/2fa/enable</c> (S2.5): finishes the enrollment with the first code of the new secret. One
/// transaction, user row first:
/// <list type="number">
/// <item>Consume the <c>setup</c> challenge (as for setup); it must carry a secret from <c>/me/2fa/setup</c>, otherwise
/// the step continues with <c>400 auth.two_factor_invalid</c>.</item>
/// <item>The code must match the new secret within ±1 time step (S2.5-4). A wrong code counts toward lockout (S2.5-6)
/// and continues with a fresh challenge holding the same secret; the attempt that locks the account ends the flow.</item>
/// <item>Success: store the secret encrypted, enable 2FA, record the accepted step (S2.5-5), renew the security stamp,
/// revoke every session of the user (S2.5-9), issue 10 recovery codes (S2.5-7), and audit
/// <c>auth.two_factor_enabled</c>. No session is created: the user signs in again with the password and a new code.</item>
/// </list>
/// </summary>
public sealed class EnableTwoFactorHandler(
    ITransactionRunner transactions,
    ITwoFactorChallengeStore challenges,
    ITwoFactorAccountService accounts,
    ISessionStore sessions,
    IAuditLog auditLog,
    TimeProvider timeProvider)
{
    public async Task<TwoFactorStep<RecoveryCodesResponse>> HandleAsync(string? challengeToken, string code, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(code);
        return await transactions.ExecuteWithOutcomeAsync<TwoFactorStep<RecoveryCodesResponse>>(async ct =>
        {
            var challenge = await challenges.ConsumeAsync(challengeToken, TwoFactorChallengePurpose.Setup, ct);
            if (challenge is null)
            {
                return TransactionOutcome<TwoFactorStep<RecoveryCodesResponse>>.Rollback(TwoFactorStep<RecoveryCodesResponse>.Failure(TwoFactorRules.ChallengeInvalid));
            }

            var account = await accounts.LockAsync(challenge.UserId, ct);
            if (!TwoFactorRules.MayContinue(account, challenge, requireEnabled: false, timeProvider.GetUtcNow()))
            {
                TwoFactorRules.RecordUnavailable(auditLog, challenge.UserId, TwoFactorAuditEvents.Steps.Enable);
                return TransactionOutcome<TwoFactorStep<RecoveryCodesResponse>>.Commit(TwoFactorStep<RecoveryCodesResponse>.Failure(TwoFactorRules.ChallengeInvalid));
            }

            var step = challenge.ProtectedPendingSecret is { } pending ? accounts.MatchPendingCode(pending, code) : null;
            if (step is null)
            {
                var reason = challenge.ProtectedPendingSecret is null ? TwoFactorAuditEvents.Reasons.SetupNotStarted : TwoFactorAuditEvents.Reasons.InvalidCode;
                var lockedOutNow = await TwoFactorRules.RecordFailureAsync(
                    accounts, auditLog, account!, TwoFactorAuditEvents.Steps.Enable, reason, authenticatedCaller: false, ct);

                // L1: as for verification, no replacement with too little lifetime left.
                if (lockedOutNow || !TwoFactorRules.CanRotate(challenge.ExpiresAt, timeProvider.GetUtcNow()))
                {
                    return TransactionOutcome<TwoFactorStep<RecoveryCodesResponse>>.Commit(TwoFactorStep<RecoveryCodesResponse>.Failure(TwoFactorRules.ChallengeInvalid));
                }

                var retry = await challenges.IssueAsync(account!.Id, TwoFactorChallengePurpose.Setup, challenge.ExpiresAt, challenge.ProtectedPendingSecret, ct);
                return TransactionOutcome<TwoFactorStep<RecoveryCodesResponse>>.Commit(TwoFactorStep<RecoveryCodesResponse>.Failure(TwoFactorRules.CodeInvalid, retry));
            }

            await accounts.EnableAsync(account!.Id, challenge.ProtectedPendingSecret!, step.Value, ct);
            await accounts.ResetFailedAttemptsAsync(account.Id, ct);
            await challenges.SupersedeAllAsync(account.Id, ct);
            var revoked = await sessions.RevokeAllForUserAsync(account.Id, SessionRevocationReasons.TwoFactorEnabled, ct);
            var codes = await accounts.ReplaceRecoveryCodesAsync(account.Id, ct);

            auditLog.Record(new AuditEvent(TwoFactorAuditEvents.Enabled, AuditOutcome.Success)
            {
                ActorUserId = account.Id,
                ActorRole = account.Role,
                EntityType = "user",
                EntityId = account.Id.ToString(),
                Metadata = new Dictionary<string, object?> { ["revokedSessions"] = revoked, ["codesIssued"] = codes.Codes.Count },
            });

            return TransactionOutcome<TwoFactorStep<RecoveryCodesResponse>>.Commit(
                TwoFactorStep<RecoveryCodesResponse>.Success(new RecoveryCodesResponse(codes.Codes)));
        }, cancellationToken);
    }
}
