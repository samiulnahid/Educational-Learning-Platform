using System.Text;

namespace LearningPlatform.Contracts.Identity;

/// <summary>
/// <c>202</c> answer of <c>POST /api/v1/auth/login</c> for a SuperAdmin (S2.5): the password was correct, but no
/// session exists yet. The intermediate challenge is only in the HttpOnly <c>lp_2fa</c> cookie, never in the body.
/// </summary>
/// <param name="Step"><c>verify</c> (enter a code: <c>POST /auth/2fa/verify</c>) or <c>setup</c> (enroll first: <c>POST /me/2fa/setup</c>).</param>
/// <param name="ExpiresAt">When the challenge ends (5 minutes after the password check); then sign in again.</param>
public sealed record TwoFactorChallengeResponse(string Step, DateTimeOffset ExpiresAt);

/// <summary>
/// <c>POST /api/v1/auth/2fa/verify</c>: exactly one of <paramref name="Code"/> (the 6-digit TOTP code) or
/// <paramref name="RecoveryCode"/> (one of the one-time recovery codes). <see cref="ToString"/> hides both.
/// </summary>
public sealed record TwoFactorVerifyRequest(string? Code, string? RecoveryCode)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Code = ").Append(Code is null ? "(none)" : "[redacted]")
            .Append(", RecoveryCode = ").Append(RecoveryCode is null ? "(none)" : "[redacted]");
        return true;
    }
}

/// <summary>
/// <c>200</c> answer of <c>POST /api/v1/me/2fa/setup</c>: the new TOTP secret, shown only here and only once (for the
/// authenticator app), and when the enrollment step ends. <see cref="ToString"/> hides the secret.
/// </summary>
/// <param name="Secret">The shared secret, base32 (RFC 4648, no padding).</param>
/// <param name="OtpAuthUri">The <c>otpauth://totp/…</c> URI with the secret and the approved parameters (SHA1, 6 digits, 30 s).</param>
/// <param name="ExpiresAt">When the enrollment step ends (the challenge's original 5-minute expiry).</param>
public sealed record TwoFactorSetupResponse(string Secret, string OtpAuthUri, DateTimeOffset ExpiresAt)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Secret = [redacted], OtpAuthUri = [redacted], ExpiresAt = ")
            .Append(ExpiresAt.ToString("O", global::System.Globalization.CultureInfo.InvariantCulture));
        return true;
    }
}

/// <summary><c>POST /api/v1/me/2fa/enable</c>: the first code from the authenticator app. <see cref="ToString"/> hides it.</summary>
public sealed record TwoFactorEnableRequest(string Code)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Code = [redacted]");
        return true;
    }
}

/// <summary>
/// <c>POST /api/v1/me/2fa/recovery-codes</c>: re-authentication with the password and a current TOTP code (S2.5-8).
/// <see cref="ToString"/> hides both.
/// </summary>
public sealed record RegenerateRecoveryCodesRequest(string Password, string Code)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Password = [redacted], Code = [redacted]");
        return true;
    }
}

/// <summary>
/// The 10 one-time recovery codes, shown only in this answer (after enabling 2FA or regenerating them). Only their
/// hashes are stored; every earlier code no longer works. <see cref="ToString"/> hides them.
/// </summary>
public sealed record RecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("RecoveryCodes = [redacted]");
        return true;
    }
}
