namespace LearningPlatform.Domain.Identity;

/// <summary>
/// Stored values of <c>identity.sessions.revoked_reason</c> (at most
/// <see cref="Session.RevokedReasonMaxLength"/> characters).
/// </summary>
public static class SessionRevocationReasons
{
    /// <summary>
    /// Revoked by migration <c>Identity_SessionSecurityStamp</c>: the session existed before sessions
    /// recorded the security stamp, so it cannot be checked and must not be used.
    /// </summary>
    public const string SecurityStampMigration = "security_stamp_migration";

    /// <summary>The user signed out.</summary>
    public const string Logout = "logout";

    /// <summary>A consumed refresh token was presented again outside the grace rules (theft).</summary>
    public const string RefreshTokenReuse = "refresh_token_reuse";

    /// <summary>A refresh found the user's security stamp changed since sign-in.</summary>
    public const string SecurityStampChanged = "security_stamp_changed";

    /// <summary>A refresh found the account no longer allowed (status or deletion).</summary>
    public const string AccountInactive = "account_inactive";

    /// <summary>The password was reset with a password-reset token (S1.4d): every session of the user ends.</summary>
    public const string PasswordReset = "password_reset";

    /// <summary>An administrator changed the account's status to a non-active one (S1.5b): every session of the user ends.</summary>
    public const string AccountStatusChanged = "account_status_changed";

    /// <summary>The user ended one of their sessions, or all their other sessions (S1.6a).</summary>
    public const string RevokedByUser = "revoked_by_user";

    /// <summary>An administrator ended every session of the user (S1.6b).</summary>
    public const string RevokedByAdmin = "revoked_by_admin";

    /// <summary>The user changed their password (S1.6c): every session ends, the current one is replaced by a new one.</summary>
    public const string PasswordChanged = "password_changed";

    /// <summary>2FA was enabled: every existing session ends (S2.5-9).</summary>
    public const string TwoFactorEnabled = "two_factor_enabled";

    /// <summary>A recovery code was used: the user's other sessions end (S2.5-10).</summary>
    public const string RecoveryCodeUsed = "recovery_code_used";

    /// <summary>2FA was reset with the local break-glass command (S2.5-11).</summary>
    public const string TwoFactorReset = "two_factor_reset";

    /// <summary>A SuperAdmin session without a verified second factor (S2.5): refused at refresh.</summary>
    public const string TwoFactorRequired = "two_factor_required";
}
