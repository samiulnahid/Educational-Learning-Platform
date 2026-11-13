using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Privacy;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.TwoFactor;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Authentication.Login;

/// <summary>
/// Signs a user in (security-zone §5, S1.3d). In one transaction: the password check (user row locked,
/// Identity lockout counter), on success the revocation of the browser's previous session, a new session
/// and refresh token, the last sign-in time, and the audit events. A failed attempt commits its counter,
/// lockout and audit events too. Every failure returns the same <c>auth.invalid_credentials</c>.
/// <para>
/// SuperAdmin (S2.5, security-zone §2d): a correct password creates <b>no session</b> (S2.5-3). Instead an intermediate
/// challenge is issued, valid 5 minutes, for <c>verify</c> (2FA enabled) or <c>setup</c> (not yet enrolled: mandatory
/// at this sign-in, no grace period, S2.5-2). The browser's previous session is ended only when the second factor
/// completes.
/// </para>
/// </summary>
public sealed class LoginHandler(
    ITransactionRunner transactions,
    IPasswordSignInService signIn,
    ISessionStore sessions,
    ITwoFactorAccountService twoFactorAccounts,
    ITwoFactorChallengeStore challenges,
    IAuditLog auditLog,
    IRequestContext requestContext,
    TimeProvider timeProvider,
    AuthenticationSettings settings)
{
    public const string AuthenticationMethod = "pwd";

    /// <summary>Stored as <c>revoked_reason</c> of the session a new sign-in replaces.</summary>
    public const string ReplacedReason = "replaced_by_sign_in";

    private static readonly Error InvalidCredentials =
        Error.Unauthorized(AuthErrorCodes.InvalidCredentials, "The email address or password is incorrect.");

    public async Task<Result<LoginResult>> HandleAsync(LoginCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (string.IsNullOrWhiteSpace(command.Email) || string.IsNullOrEmpty(command.Password))
        {
            return InvalidCredentials;
        }

        return await transactions.ExecuteAsync<Result<LoginResult>>(async token =>
        {
            var check = await signIn.CheckPasswordAsync(command.Email.Trim(), command.Password, token);
            if (!check.Succeeded)
            {
                RecordFailure(command.Email, check);
                return InvalidCredentials;
            }

            var user = check.User!;
            if (TwoFactorPolicy.IsRequiredFor(user.Role))
            {
                return await IssueChallengeAsync(user, token);
            }

            var replaced = await RevokePresentedSessionsAsync(command, token);
            var expiresAt = timeProvider.GetUtcNow().Add(settings.RefreshTokenLifetime);
            var sessionId = await sessions.CreateAsync(
                new NewSession(user.Id, expiresAt, requestContext.IpAddress, requestContext.UserAgent),
                token);
            var refreshToken = await sessions.AddRefreshTokenAsync(sessionId, expiresAt, token);

            auditLog.Record(new AuditEvent(AuthAuditEvents.SignedIn, AuditOutcome.Success)
            {
                ActorUserId = user.Id,
                ActorRole = user.Role,
                EntityType = "user",
                EntityId = user.Id.ToString(),
                Metadata = new Dictionary<string, object?>
                {
                    ["sessionId"] = sessionId,
                    ["method"] = AuthenticationMethod,
                    ["replacedSessions"] = replaced.Count,
                    // S1.8: which sessions this browser's sign-in ended (e.g. another account on a shared
                    // device). Ids only: never tokens or cookies.
                    ["replacedSessionIds"] = replaced.Select(s => s.SessionId).ToArray(),
                },
            });

            return LoginResult.Signed(new LoginSucceeded(user, sessionId, refreshToken, expiresAt));
        }, cancellationToken);
    }

    /// <summary>
    /// The SuperAdmin's second step (the user's row is still locked by the password check): supersede earlier
    /// challenges, issue one for <c>verify</c> or <c>setup</c>, and audit that a second factor is required.
    /// </summary>
    private async Task<Result<LoginResult>> IssueChallengeAsync(SignedInUser user, CancellationToken cancellationToken)
    {
        var account = await twoFactorAccounts.LockAsync(user.Id, cancellationToken)
            ?? throw new InvalidOperationException("The signed-in account must exist.");
        var purpose = account.TwoFactorEnabled ? TwoFactorChallengePurpose.Verify : TwoFactorChallengePurpose.Setup;
        var issued = await challenges.IssueAsync(
            user.Id,
            purpose,
            timeProvider.GetUtcNow().Add(TwoFactorPolicy.ChallengeLifetime),
            protectedPendingSecret: null,
            cancellationToken);

        auditLog.Record(new AuditEvent(TwoFactorAuditEvents.Required, AuditOutcome.Success)
        {
            ActorUserId = user.Id,
            ActorRole = user.Role,
            EntityType = "user",
            EntityId = user.Id.ToString(),
            Metadata = new Dictionary<string, object?>
            {
                ["step"] = purpose == TwoFactorChallengePurpose.Verify ? TwoFactorAuditEvents.Steps.Verify : TwoFactorAuditEvents.Steps.Setup,
            },
        });

        return LoginResult.ChallengeRequired(issued);
    }

    /// <summary>
    /// Ends the sessions this browser presented: the valid access token's and the refresh cookie's (usually the same
    /// one). They can differ, so the store locks them in the database's id order (S1.8): one at a time in arbitrary
    /// order could deadlock with a concurrent revoke-others, password change, status change or administrator revocation.
    /// </summary>
    private async Task<IReadOnlyList<SessionOwner>> RevokePresentedSessionsAsync(LoginCommand command, CancellationToken cancellationToken)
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

        return await sessions.RevokeManyAsync(presented, ReplacedReason, cancellationToken);
    }

    private void RecordFailure(string email, PasswordSignInResult check)
    {
        var known = check.UserId is not null;
        var metadata = new Dictionary<string, object?> { ["reason"] = AuthAuditEvents.ReasonFor(check.Failure) };
        if (!known)
        {
            // D-7: an unknown address is kept only masked; known accounts are referenced by id.
            metadata["email"] = EmailMask.Mask(email);
        }

        auditLog.Record(new AuditEvent(AuthAuditEvents.SignInFailed, AuditOutcome.Failure)
        {
            EntityType = known ? "user" : null,
            EntityId = check.UserId?.ToString(),
            Metadata = metadata,
        });

        if (check.LockedOutNow)
        {
            auditLog.Record(new AuditEvent(AuthAuditEvents.LockedOut, AuditOutcome.Failure)
            {
                EntityType = "user",
                EntityId = check.UserId!.Value.ToString(),
                Metadata = new Dictionary<string, object?> { ["source"] = "failed_sign_ins" },
            });
        }
    }
}
