using System.Text;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Me.ChangePassword;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.TwoFactor.RecoveryCodes;

/// <summary>
/// <c>POST /api/v1/me/2fa/recovery-codes</c> (S2.5-8): a signed-in SuperAdmin (whose session passed the second factor)
/// replaces all recovery codes. One transaction with an explicit outcome, user row first:
/// <list type="number">
/// <item>Only SuperAdmin (<c>403 auth.forbidden</c> otherwise). The account must still sign in and have 2FA enabled, and the caller's session be active (locked next);
/// otherwise <c>401 auth.session_invalid</c>.</item>
/// <item>Re-authentication with the password <b>and</b> a current TOTP code. While locked out, or with a wrong password,
/// <c>400 auth.password_incorrect</c>; a wrong or reused code, <c>400 auth.two_factor_invalid</c>. Both failures count
/// toward lockout and are committed.</item>
/// <item>Success: every earlier code is removed, 10 new ones are issued (shown once), and
/// <c>auth.recovery_codes_regenerated</c> is audited. Sessions are not changed.</item>
/// </list>
/// </summary>
public sealed class RegenerateRecoveryCodesHandler(
    ITransactionRunner transactions,
    ITwoFactorAccountService accounts,
    ISessionStore sessions,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
{
    public static readonly Error Forbidden =
        Error.Forbidden(ErrorCodes.Forbidden, "You do not have permission to perform this action.");

    public async Task<Result<RecoveryCodesResponse>> HandleAsync(RegenerateRecoveryCodesRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser is not { UserId: { } userId, SessionId: { } sessionId })
        {
            return ChangeMyPasswordHandler.SessionInvalid;
        }

        return await transactions.ExecuteWithOutcomeAsync<Result<RecoveryCodesResponse>>(async ct =>
        {
            var account = await accounts.LockAsync(userId, ct);
            if (account is not null && !TwoFactorPolicy.IsRequiredFor(account.Role))
            {
                // Only SuperAdmin has two-factor authentication (S2.5-1).
                return TransactionOutcome<Result<RecoveryCodesResponse>>.Rollback(Forbidden);
            }

            if (account is null
                || !AccountAccess.IsAllowed(account.Status, account.SuspendedUntil, timeProvider.GetUtcNow())
                || !account.TwoFactorEnabled
                || !await sessions.LockActiveAsync(userId, sessionId, ct))
            {
                return TransactionOutcome<Result<RecoveryCodesResponse>>.Rollback(ChangeMyPasswordHandler.SessionInvalid);
            }

            if (account.IsLockedOut)
            {
                return TransactionOutcome<Result<RecoveryCodesResponse>>.Rollback(ChangeMyPasswordHandler.PasswordIncorrect);
            }

            if (!await accounts.CheckPasswordAsync(userId, request.Password, ct))
            {
                await RecordFailureAsync(account, "invalid_password", ct);
                return TransactionOutcome<Result<RecoveryCodesResponse>>.Commit(ChangeMyPasswordHandler.PasswordIncorrect);
            }

            var verification = await accounts.VerifyCodeAsync(userId, request.Code, ct);
            if (verification == TotpVerification.SecretUnavailable)
            {
                // L3: fail closed without counting a failure (an infrastructure fault, not a wrong code).
                TwoFactorRules.RecordSecretUnavailable(auditLog, userId, TwoFactorAuditEvents.Steps.Regenerate);
                return TransactionOutcome<Result<RecoveryCodesResponse>>.Commit(TwoFactorRules.CodeInvalid);
            }

            if (verification != TotpVerification.Accepted)
            {
                var reason = verification == TotpVerification.Replayed ? TwoFactorAuditEvents.Reasons.ReplayedCode : TwoFactorAuditEvents.Reasons.InvalidCode;
                await RecordFailureAsync(account, reason, ct);
                return TransactionOutcome<Result<RecoveryCodesResponse>>.Commit(TwoFactorRules.CodeInvalid);
            }

            await accounts.ResetFailedAttemptsAsync(userId, ct);
            var codes = await accounts.ReplaceRecoveryCodesAsync(userId, ct);
            auditLog.Record(new AuditEvent(TwoFactorAuditEvents.RecoveryCodesRegenerated, AuditOutcome.Success)
            {
                EntityType = "user",
                EntityId = userId.ToString(),
                Metadata = new Dictionary<string, object?> { ["codesIssued"] = codes.Codes.Count, ["codesRemoved"] = codes.Removed },
            });

            return TransactionOutcome<Result<RecoveryCodesResponse>>.Commit(new RecoveryCodesResponse(codes.Codes));
        }, cancellationToken);
    }

    private Task RecordFailureAsync(TwoFactorAccount account, string reason, CancellationToken cancellationToken) =>
        TwoFactorRules.RecordFailureAsync(
            accounts, auditLog, account, TwoFactorAuditEvents.Steps.Regenerate, reason, authenticatedCaller: true, cancellationToken);
}

/// <summary>
/// The local break-glass reset of a SuperAdmin's 2FA (S2.5-11). Only the API's command mode creates it; there is no
/// HTTP endpoint. <paramref name="Confirmation"/> must repeat <paramref name="Email"/> exactly.
/// </summary>
public sealed record ResetSuperAdminTwoFactorCommand(string Email, string Confirmation)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Email = ").Append(Common.Privacy.EmailMask.Mask(Email)).Append(", Confirmation = [redacted]");
        return true;
    }
}

/// <summary>
/// Break-glass (S2.5-11, security-zone §2d): for a SuperAdmin who lost both the authenticator and the recovery codes.
/// It runs only in the API's local command mode, after the operator repeated the account's email exactly. One
/// transaction, user row first: disable 2FA, remove the secret, every recovery code and the replay marker, renew the
/// security stamp, supersede outstanding challenges, revoke every session, and audit
/// <c>identity.superadmin_two_factor_reset</c> (source <c>break_glass_cli</c>). The next sign-in must enroll again
/// (S2.5-2). Unknown or non-SuperAdmin accounts and accounts without 2FA change nothing.
/// </summary>
public sealed class ResetSuperAdminTwoFactorHandler(
    ITransactionRunner transactions,
    ITwoFactorAccountService accounts,
    ITwoFactorChallengeStore challenges,
    ISessionStore sessions,
    IAuditLog auditLog)
{
    public const string Source = "break_glass_cli";

    public static readonly Error NotConfirmed = Error.Validation(
        IdentityErrorCodes.TwoFactorResetNotConfirmed,
        "The confirmation must repeat the account's email address exactly.");

    public static readonly Error AccountNotFound = Error.NotFound(
        IdentityErrorCodes.TwoFactorResetAccountNotFound,
        "No SuperAdmin account with this email address exists.");

    public static readonly Error NotEnrolled = Error.BusinessRule(
        IdentityErrorCodes.TwoFactorResetNotEnrolled,
        "This SuperAdmin has no two-factor authentication enabled; nothing was changed.");

    public async Task<Result<Guid>> HandleAsync(ResetSuperAdminTwoFactorCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var email = command.Email.Trim();
        if (email.Length == 0 || !string.Equals(email, command.Confirmation.Trim(), StringComparison.Ordinal))
        {
            return NotConfirmed;
        }

        return await transactions.ExecuteWithOutcomeAsync<Result<Guid>>(async ct =>
        {
            var userId = await accounts.FindByEmailAsync(email, ct);
            var account = userId is { } id ? await accounts.LockAsync(id, ct) : null;
            if (account is null || !TwoFactorPolicy.IsRequiredFor(account.Role))
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AccountNotFound);
            }

            if (!account.TwoFactorEnabled)
            {
                return TransactionOutcome<Result<Guid>>.Rollback(NotEnrolled);
            }

            var removedCodes = await accounts.ResetAsync(account.Id, ct);
            await challenges.SupersedeAllAsync(account.Id, ct);
            var revoked = await sessions.RevokeAllForUserAsync(account.Id, SessionRevocationReasons.TwoFactorReset, ct);
            auditLog.Record(new AuditEvent(TwoFactorAuditEvents.SuperAdminReset, AuditOutcome.Success)
            {
                EntityType = "user",
                EntityId = account.Id.ToString(),
                Metadata = new Dictionary<string, object?>
                {
                    ["source"] = Source,
                    ["revokedSessions"] = revoked,
                    ["codesRemoved"] = removedCodes,
                },
            });

            return TransactionOutcome<Result<Guid>>.Commit(account.Id);
        }, cancellationToken);
    }
}
