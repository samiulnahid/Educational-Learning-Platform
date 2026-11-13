namespace LearningPlatform.Domain.Identity;

/// <summary>
/// The approved SuperAdmin two-factor rules (security-zone §2d, S2.5-1 to S2.5-12): TOTP with SHA-1, 6 digits, a
/// 30-second period and a fixed window of one time step on either side; 10 one-time recovery codes; a 5-minute
/// intermediate challenge after a correct password.
/// </summary>
public static class TwoFactorPolicy
{
    /// <summary>Only SuperAdmin is in scope (S2.5-1); for SuperAdmin, 2FA is mandatory.</summary>
    public static bool IsRequiredFor(string role) => string.Equals(role, SystemRoles.SuperAdmin, StringComparison.Ordinal);

    /// <summary>Digits of a TOTP code (S2.5-4).</summary>
    public const int CodeDigits = 6;

    /// <summary>TOTP period in seconds (S2.5-4).</summary>
    public const int PeriodSeconds = 30;

    /// <summary>Accepted time steps on either side of the current one (S2.5-4).</summary>
    public const int AllowedSkewSteps = 1;

    /// <summary>Length of a new TOTP secret in bytes (160 bits, the size RFC 4226 recommends for HMAC-SHA-1).</summary>
    public const int SecretBytes = 20;

    /// <summary>Recovery codes issued at a time (S2.5-7).</summary>
    public const int RecoveryCodeCount = 10;

    /// <summary>
    /// Lifetime of the intermediate challenge, counted from the correct password (S2.5-3). It is absolute: a
    /// rotated challenge keeps the original expiry.
    /// </summary>
    public static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(5);
}

/// <summary>What an intermediate two-factor challenge allows (S2.5-3). Stored as text.</summary>
public enum TwoFactorChallengePurpose
{
    /// <summary>Enter a TOTP or recovery code to complete the sign-in (2FA already enabled).</summary>
    Verify,

    /// <summary>Enroll: get a new secret and enable 2FA with a first code (2FA not yet enabled, S2.5-2).</summary>
    Setup,
}
