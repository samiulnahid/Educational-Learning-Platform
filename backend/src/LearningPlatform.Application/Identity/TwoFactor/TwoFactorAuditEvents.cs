namespace LearningPlatform.Application.Identity.TwoFactor;

/// <summary>
/// Audit actions of SuperAdmin two-factor authentication (security-zone §9, S2.5). Entity: the <c>user</c>. Metadata
/// never holds secrets, codes, tokens or the challenge value (metadata keys avoid the redactor's sensitive words, so
/// counts stay readable).
/// </summary>
public static class TwoFactorAuditEvents
{
    /// <summary>The password was correct; a challenge was issued (metadata: <c>step</c> = <c>verify</c> or <c>setup</c>).</summary>
    public const string Required = "auth.two_factor_required";

    /// <summary>A code was not accepted (metadata: <c>step</c>, <c>reason</c>); counted toward lockout.</summary>
    public const string Failed = "auth.two_factor_failed";

    /// <summary>A new secret was generated for enrollment (no secret in the event).</summary>
    public const string SetupStarted = "auth.two_factor_setup_started";

    /// <summary>2FA was enabled (metadata: <c>revokedSessions</c>, <c>codesIssued</c>).</summary>
    public const string Enabled = "auth.two_factor_enabled";

    /// <summary>A recovery code completed a sign-in (metadata: <c>remainingCodes</c>, <c>revokedSessions</c>).</summary>
    public const string RecoveryCodeUsed = "auth.recovery_code_used";

    /// <summary>The recovery codes were replaced (metadata: <c>codesIssued</c>, <c>codesRemoved</c>).</summary>
    public const string RecoveryCodesRegenerated = "auth.recovery_codes_regenerated";

    /// <summary>
    /// The local break-glass command reset a SuperAdmin's 2FA (S2.5-11). No actor (a local operator); metadata:
    /// <c>source</c> = <c>break_glass_cli</c>, <c>revokedSessions</c>, <c>codesRemoved</c>.
    /// </summary>
    public const string SuperAdminReset = "identity.superadmin_two_factor_reset";

    /// <summary>The <c>step</c> values.</summary>
    public static class Steps
    {
        public const string Verify = "verify";
        public const string Setup = "setup";
        public const string Enable = "enable";
        public const string Regenerate = "regenerate";
    }

    /// <summary>The <c>reason</c> values of <see cref="Failed"/>; never sent to clients.</summary>
    public static class Reasons
    {
        public const string InvalidCode = "invalid_code";
        public const string ReplayedCode = "replayed_code";
        public const string InvalidRecoveryCode = "invalid_recovery_code";
        public const string SetupNotStarted = "setup_not_started";
        public const string AccountUnavailable = "account_unavailable";

        /// <summary>The stored secret could not be decrypted (review L3); not counted toward lockout.</summary>
        public const string SecretUnavailable = "secret_unavailable";

        /// <summary>Too little lifetime was left to continue the step (review L1).</summary>
        public const string ChallengeExpiring = "challenge_expiring";
    }

    /// <summary>The <c>method</c> of <c>auth.sign_in</c> after a second factor.</summary>
    public const string MethodTotp = "pwd+totp";

    public const string MethodRecoveryCode = "pwd+recovery_code";

    /// <summary>The <c>source</c> of <c>auth.lockout</c> after failed second-factor attempts.</summary>
    public const string LockoutSource = "failed_two_factor";
}
