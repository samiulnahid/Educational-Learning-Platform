using System.Text;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.TwoFactor;

/// <summary>
/// The intermediate two-factor challenges (security-zone §2d, S2.5-3). Values are 256-bit random, base64url; only their
/// SHA-256 is stored. Every method must run inside <c>ITransactionRunner</c>; nothing is saved here.
/// </summary>
public interface ITwoFactorChallengeStore
{
    /// <summary>
    /// Stages a challenge for the user and supersedes the user's other unconsumed challenges, so only the newest works.
    /// It records the SHA-256 of the user's current security stamp (as tracked in this unit of work). The caller holds
    /// the user's row lock. <paramref name="protectedPendingSecret"/> is a Data Protection payload, never plain text.
    /// </summary>
    Task<IssuedTwoFactorChallenge> IssueAsync(
        Guid userId,
        TwoFactorChallengePurpose purpose,
        DateTimeOffset expiresAt,
        string? protectedPendingSecret,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Consumes a challenge atomically: it must exist, have exactly this purpose, be unconsumed and unexpired. The
    /// owner's user row is locked first (lock order: user, then challenge), then one conditional
    /// <c>UPDATE … RETURNING</c> decides, so exactly one concurrent caller succeeds. <c>null</c> for every unusable
    /// value (never distinguished).
    /// </summary>
    Task<ConsumedTwoFactorChallenge?> ConsumeAsync(string? value, TwoFactorChallengePurpose purpose, CancellationToken cancellationToken = default);

    /// <summary>Supersedes every unconsumed challenge of the user (the caller holds the user's row lock).</summary>
    Task<int> SupersedeAllAsync(Guid userId, CancellationToken cancellationToken = default);
}

/// <summary>A newly issued challenge. The value goes only into the HttpOnly cookie; <see cref="ToString"/> hides it.</summary>
public sealed record IssuedTwoFactorChallenge(string Value, TwoFactorChallengePurpose Purpose, DateTimeOffset ExpiresAt)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Value = [redacted], Purpose = ").Append(Purpose).Append(", ExpiresAt = ")
            .Append(ExpiresAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        return true;
    }
}

/// <param name="SecurityStampMatches">The user's current security stamp is the one recorded at issue time.</param>
/// <param name="ProtectedPendingSecret">The Data Protection payload of the secret being enrolled, if any.</param>
public sealed record ConsumedTwoFactorChallenge(Guid UserId, DateTimeOffset ExpiresAt, bool SecurityStampMatches, string? ProtectedPendingSecret)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("UserId = ").Append(UserId).Append(", PendingSecret = ").Append(ProtectedPendingSecret is null ? "(none)" : "[redacted]");
        return true;
    }
}

/// <summary>
/// A SuperAdmin's second factor (security-zone §2d, S2.5-4 to S2.5-11), implemented with Identity in Infrastructure.
/// The TOTP secret is encrypted with Data Protection; recovery codes are stored as SHA-256 hashes; nothing secret is
/// ever logged. Every method must run inside <c>ITransactionRunner</c> after <see cref="LockAsync"/> (lock order: user
/// row first); changes are staged or written in the caller's transaction.
/// </summary>
public interface ITwoFactorAccountService
{
    /// <summary>Locks the user's row (<c>FOR UPDATE</c>) and returns what the two-factor steps decide on; <c>null</c> when missing or deleted.</summary>
    Task<TwoFactorAccount?> LockAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>The non-deleted user with this email address (normalized like sign-in), or <c>null</c>.</summary>
    Task<Guid?> FindByEmailAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts a failed second-factor attempt on the account's lockout counter (S2.5-6, D15). Returns whether this
    /// attempt locked the account (the end is set with the injected clock).
    /// </summary>
    Task<bool> RecordFailedAttemptAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Clears the failure counter after a completed second factor or enrollment (review H1).</summary>
    Task ResetFailedAttemptsAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records the completed sign-in (<c>last_login_at</c>) after the second factor (review M1); a correct password alone
    /// does not count as a sign-in for a role that requires 2FA.
    /// </summary>
    Task RecordSignInAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Checks the password without changing the failure counter (re-authentication, S2.5-8).</summary>
    Task<bool> CheckPasswordAsync(Guid userId, string password, CancellationToken cancellationToken = default);

    /// <summary>A new random TOTP secret for enrollment: its plain form (shown once) and its Data Protection payload.</summary>
    PendingTotpSecret CreatePendingSecret(string accountName);

    /// <summary>The accepted time step when <paramref name="code"/> matches the pending secret (±1 step), else <c>null</c>.</summary>
    long? MatchPendingCode(string protectedPendingSecret, string code);

    /// <summary>
    /// Checks a TOTP code against the enabled secret (S2.5-4) and, when it matches, records its time step atomically,
    /// so a code is never accepted twice (S2.5-5): a step not newer than the last accepted one is
    /// <see cref="TotpVerification.Replayed"/>.
    /// </summary>
    Task<TotpVerification> VerifyCodeAsync(Guid userId, string code, CancellationToken cancellationToken = default);

    /// <summary>
    /// Enables 2FA with the enrolled secret (stored encrypted), records the accepted step and renews the security
    /// stamp, so every earlier session and challenge stops working.
    /// </summary>
    Task EnableAsync(Guid userId, string protectedPendingSecret, long acceptedTimeStep, CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces every recovery code of the user with <see cref="TwoFactorPolicy.RecoveryCodeCount"/> new ones (only
    /// their hashes are stored) and returns the new codes once.
    /// </summary>
    Task<NewRecoveryCodes> ReplaceRecoveryCodesAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Consumes a recovery code atomically (one conditional update: exactly one concurrent caller succeeds, S2.5-10).
    /// Returns how many unused codes remain, or <c>null</c> when the code was not accepted.
    /// </summary>
    Task<int?> ConsumeRecoveryCodeAsync(Guid userId, string code, CancellationToken cancellationToken = default);

    /// <summary>
    /// Break-glass reset (S2.5-11): disables 2FA, removes the secret, every recovery code and the replay marker, and
    /// renews the security stamp. Returns how many recovery codes were removed.
    /// </summary>
    Task<int> ResetAsync(Guid userId, CancellationToken cancellationToken = default);
}

/// <summary>What the two-factor steps need to know about a locked account. Never secrets.</summary>
public sealed record TwoFactorAccount(
    Guid Id,
    string Role,
    string Email,
    string FullName,
    string? PreferredLanguageCode,
    AccountStatus Status,
    DateTimeOffset? SuspendedUntil,
    bool IsLockedOut,
    bool TwoFactorEnabled,
    IReadOnlyList<string> Permissions);

public enum TotpVerification
{
    Accepted,

    /// <summary>Wrong, malformed, outside the ±1 step window, or no secret is enabled.</summary>
    Invalid,

    /// <summary>A correct code of a time step that was already used (S2.5-5).</summary>
    Replayed,

    /// <summary>
    /// The stored secret cannot be decrypted (Data Protection key lost or revoked, payload damaged): an infrastructure
    /// failure, not a wrong code (review L3). Fails closed; never counted toward lockout; logged server-side.
    /// </summary>
    SecretUnavailable,
}

/// <summary>A secret being enrolled. <see cref="Secret"/> and <see cref="OtpAuthUri"/> are shown once; <see cref="ToString"/> hides them.</summary>
public sealed record PendingTotpSecret(string Secret, string OtpAuthUri, string ProtectedSecret)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Secret = [redacted]");
        return true;
    }
}

/// <summary>New recovery codes (shown once; <see cref="ToString"/> hides them) and how many earlier ones were removed.</summary>
public sealed record NewRecoveryCodes(IReadOnlyList<string> Codes, int Removed)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Codes = [redacted], Removed = ").Append(Removed);
        return true;
    }
}
