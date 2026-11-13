using System.Text;
using FluentValidation;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Authentication.Login;
using LearningPlatform.Application.Identity.PasswordReset.ResetPassword;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Me.ChangePassword;

/// <summary>Shape of a password change only; the policy is Identity's and the current password is verified by the handler.</summary>
internal sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        // The same bound as sign-in: it caps the cost of password hashing.
        RuleFor(request => request.CurrentPassword).NotEmpty().MaximumLength(LoginRequestValidator.PasswordMaxLength);
        RuleFor(request => request.NewPassword).NotEmpty().MaximumLength(LoginRequestValidator.PasswordMaxLength);
    }
}

/// <summary>A successful password change: the replacement session and its refresh token (for the new cookies).</summary>
public sealed record PasswordChanged(Guid UserId, string Role, Guid SessionId, string RefreshToken, DateTimeOffset RefreshTokenExpiresAt)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("UserId = ").Append(UserId).Append(", Role = ").Append(Role).Append(", SessionId = ").Append(SessionId)
            .Append(", RefreshToken = [redacted]");
        return true;
    }
}

/// <summary>
/// <c>PUT /api/v1/me/password</c> (S1.6c). One transaction with an explicit outcome, user row first:
/// <list type="number">
/// <item>Lock the user's row; the account must still be allowed, and the caller's session (locked next) still active,
/// otherwise <c>401 auth.session_invalid</c> (a concurrent status change, reset or password change won).</item>
/// <item>Verify the current password through Identity. A wrong one (or any attempt while locked out) is the generic
/// <c>400 auth.password_incorrect</c>; the failure count and a new lockout are committed (with <c>auth.lockout</c>),
/// nothing else changes.</item>
/// <item>The new password must pass the policy (<c>400 validation.failed</c>, everything rolled back).</item>
/// <item>Replace the password (new hash, new security stamp, failure count cleared), supersede outstanding
/// password-reset links (invitation and verification links are left alone), revoke every session including the
/// current one (<c>password_changed</c>), create the replacement session under the new stamp with its refresh token,
/// and audit <c>auth.password_changed</c>; commit all of it together.</item>
/// </list>
/// The API then issues the new access token and cookies. Old cookies of every session stop working at once.
/// </summary>
public sealed class ChangeMyPasswordHandler(
    ITransactionRunner transactions,
    IUserAccountService accounts,
    IAccountTokenStore tokens,
    ISessionStore sessions,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    IRequestContext requestContext,
    TimeProvider timeProvider,
    AuthenticationSettings settings)
{
    public static readonly Error PasswordIncorrect =
        Error.Validation(AuthErrorCodes.PasswordIncorrect, "The current password is incorrect.");

    public static readonly Error SessionInvalid =
        Error.Unauthorized(AuthErrorCodes.SessionInvalid, "The session is no longer valid. Sign in again.");

    public async Task<Result<PasswordChanged>> HandleAsync(ChangePasswordRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser is not { UserId: { } userId, SessionId: { } currentSessionId })
        {
            return SessionInvalid;
        }

        return await transactions.ExecuteWithOutcomeAsync<Result<PasswordChanged>>(async ct =>
        {
            var account = await accounts.LockForStatusChangeAsync(userId, ct);
            if (account is null
                || !AccountAccess.IsAllowed(account.Status, account.SuspendedUntil, timeProvider.GetUtcNow())
                || !await sessions.LockActiveAsync(userId, currentSessionId, ct))
            {
                return TransactionOutcome<Result<PasswordChanged>>.Rollback(SessionInvalid);
            }

            var change = await accounts.ChangePasswordAsync(userId, request.CurrentPassword, request.NewPassword, ct);
            switch (change.Outcome)
            {
                case PasswordChangeOutcome.IncorrectPassword:
                    if (change.LockedOutNow)
                    {
                        auditLog.Record(new AuditEvent(AuthAuditEvents.LockedOut, AuditOutcome.Failure)
                        {
                            EntityType = "user",
                            EntityId = userId.ToString(),
                            Metadata = new Dictionary<string, object?> { ["source"] = "failed_password_changes" },
                        });
                    }

                    // Committed: the failure count (and a lockout) must persist.
                    return TransactionOutcome<Result<PasswordChanged>>.Commit(PasswordIncorrect);
                case PasswordChangeOutcome.PasswordRejected:
                    return TransactionOutcome<Result<PasswordChanged>>.Rollback(ResetPasswordHandler.PasswordRejected);
            }

            var superseded = await tokens.SupersedeAsync(userId, AccountTokenPurpose.PasswordReset, ct);
            var revoked = await sessions.RevokeAllForUserAsync(userId, SessionRevocationReasons.PasswordChanged, ct);
            var expiresAt = timeProvider.GetUtcNow().Add(settings.RefreshTokenLifetime);
            var role = SystemRoles.All.Single(r => r.Id == account.RoleId).Name;

            // S2.5: a SuperAdmin's current session can only be valid with a verified second factor (SessionValidator),
            // so the replacement session of the same user keeps it; no other role uses it.
            var newSessionId = await sessions.CreateAsync(
                new NewSession(userId, expiresAt, requestContext.IpAddress, requestContext.UserAgent, MfaVerified: TwoFactorPolicy.IsRequiredFor(role)), ct);
            var refreshToken = await sessions.AddRefreshTokenAsync(newSessionId, expiresAt, ct);

            auditLog.Record(new AuditEvent(AuthAuditEvents.PasswordChanged, AuditOutcome.Success)
            {
                EntityType = "user",
                EntityId = userId.ToString(),
                Metadata = new Dictionary<string, object?>
                {
                    ["revokedSessions"] = revoked,
                    ["replacedSessionId"] = currentSessionId,
                    ["newSessionId"] = newSessionId,
                    ["superseded"] = superseded,
                },
            });

            return TransactionOutcome<Result<PasswordChanged>>.Commit(new PasswordChanged(userId, role, newSessionId, refreshToken, expiresAt));
        }, cancellationToken);
    }
}
