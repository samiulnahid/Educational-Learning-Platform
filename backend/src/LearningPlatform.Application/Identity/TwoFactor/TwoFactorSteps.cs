using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.TwoFactor;

/// <summary>
/// The outcome of a challenge-based two-factor step (S2.5): a value or an error, plus the challenge to continue with.
/// <see cref="NextChallenge"/> is set when the flow continues (the presented challenge was consumed and replaced, with
/// the same expiry); otherwise the API clears the challenge cookie.
/// </summary>
public sealed record TwoFactorStep<T>(T? Value, Error? Error, IssuedTwoFactorChallenge? NextChallenge)
    where T : class
{
    public bool IsSuccess => Error is null;

    public static TwoFactorStep<T> Success(T value, IssuedTwoFactorChallenge? next = null) => new(value, null, next);

    public static TwoFactorStep<T> Failure(Error error, IssuedTwoFactorChallenge? next = null) => new(null, error, next);
}

/// <summary>Shared rules of the two-factor steps (security-zone §2d).</summary>
public static class TwoFactorRules
{
    public static readonly Error CodeInvalid =
        Error.Validation(AuthErrorCodes.TwoFactorInvalid, "The code is not valid. Enter the current code from your authenticator app.");

    public static readonly Error ChallengeInvalid =
        Error.Validation(AuthErrorCodes.TwoFactorChallengeInvalid, "This sign-in step is no longer valid. Sign in again.");

    /// <summary>
    /// The least lifetime a replacement challenge must have left (review L1). A rotated challenge keeps the original
    /// absolute expiry; with less than this left, the flow ends with <see cref="ChallengeInvalid"/> instead.
    /// </summary>
    public static readonly TimeSpan MinimumRemainingLifetime = TimeSpan.FromSeconds(1);

    /// <summary>Whether a replacement with the original <paramref name="expiresAt"/> can still be issued at <paramref name="now"/>.</summary>
    public static bool CanRotate(DateTimeOffset expiresAt, DateTimeOffset now) => expiresAt - now >= MinimumRemainingLifetime;

    /// <summary>
    /// Whether a consumed challenge may continue for this account: it still exists, may sign in, is not locked out, is
    /// still a SuperAdmin, its security stamp is unchanged, and 2FA is (or is not yet) enabled as the step requires.
    /// </summary>
    public static bool MayContinue(TwoFactorAccount? account, ConsumedTwoFactorChallenge challenge, bool requireEnabled, DateTimeOffset now) =>
        account is not null
        && AccountAccess.IsAllowed(account.Status, account.SuspendedUntil, now)
        && !account.IsLockedOut
        && TwoFactorPolicy.IsRequiredFor(account.Role)
        && challenge.SecurityStampMatches
        && account.TwoFactorEnabled == requireEnabled;

    /// <summary>The signed-in user of a completed two-factor sign-in (for the <c>/me</c>-shaped answer).</summary>
    public static SignedInUser ToSignedInUser(TwoFactorAccount account) =>
        new(account.Id, account.Email, account.FullName, account.Role, account.PreferredLanguageCode, account.Permissions);

    /// <summary>
    /// Records a rejected code: the failure count (and a lockout) and the audit events. Returns whether the account is
    /// locked now. The caller commits. <paramref name="authenticatedCaller"/>: only a signed-in owner (recovery-code
    /// regeneration) is the event's actor; a challenge-based attempt is unauthenticated, so the account is only the
    /// entity, as for <c>auth.sign_in_failed</c> (review L2).
    /// </summary>
    public static async Task<bool> RecordFailureAsync(
        ITwoFactorAccountService accounts,
        IAuditLog auditLog,
        TwoFactorAccount account,
        string step,
        string reason,
        bool authenticatedCaller,
        CancellationToken cancellationToken)
    {
        var lockedOutNow = await accounts.RecordFailedAttemptAsync(account.Id, cancellationToken);
        auditLog.Record(new AuditEvent(TwoFactorAuditEvents.Failed, AuditOutcome.Failure)
        {
            ActorUserId = authenticatedCaller ? account.Id : null,
            ActorRole = authenticatedCaller ? account.Role : null,
            EntityType = "user",
            EntityId = account.Id.ToString(),
            Metadata = new Dictionary<string, object?> { ["step"] = step, ["reason"] = reason },
        });
        if (lockedOutNow)
        {
            auditLog.Record(new AuditEvent(AuthAuditEvents.LockedOut, AuditOutcome.Failure)
            {
                EntityType = "user",
                EntityId = account.Id.ToString(),
                Metadata = new Dictionary<string, object?> { ["source"] = TwoFactorAuditEvents.LockoutSource },
            });
        }

        return lockedOutNow;
    }

    /// <summary>
    /// The audit event of a stored secret that cannot be decrypted (review L3): not a wrong code, so the failure count is
    /// not changed. Entity only; no secret, payload or code.
    /// </summary>
    public static void RecordSecretUnavailable(IAuditLog auditLog, Guid userId, string step) =>
        auditLog.Record(new AuditEvent(TwoFactorAuditEvents.Failed, AuditOutcome.Failure)
        {
            EntityType = "user",
            EntityId = userId.ToString(),
            Metadata = new Dictionary<string, object?> { ["step"] = step, ["reason"] = TwoFactorAuditEvents.Reasons.SecretUnavailable },
        });

    /// <summary>The audit event of a consumed challenge that can no longer continue (the account changed meanwhile).</summary>
    public static void RecordUnavailable(IAuditLog auditLog, Guid userId, string step) =>
        auditLog.Record(new AuditEvent(TwoFactorAuditEvents.Failed, AuditOutcome.Failure)
        {
            EntityType = "user",
            EntityId = userId.ToString(),
            Metadata = new Dictionary<string, object?> { ["step"] = step, ["reason"] = TwoFactorAuditEvents.Reasons.AccountUnavailable },
        });
}
