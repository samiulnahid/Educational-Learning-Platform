namespace LearningPlatform.Application.Identity.Authentication;

/// <summary>Audit actions and failure reasons of sign-in (security-zone §9, approved decision D-7).</summary>
public static class AuthAuditEvents
{
    public const string SignedIn = "auth.sign_in";
    public const string SignInFailed = "auth.sign_in_failed";
    public const string LockedOut = "auth.lockout";
    public const string SignedOut = "auth.sign_out";
    public const string RefreshTokenReused = "auth.refresh_token_reused";

    /// <summary>
    /// A password reset was requested (S1.4d). <c>Success</c>: a token was issued (metadata: <c>superseded</c> earlier
    /// links, expiry). <c>Failure</c>: no token, with a <c>reason</c> (unknown accounts only as a masked address).
    /// </summary>
    public const string PasswordResetRequested = "auth.password_reset_requested";

    /// <summary>The password was reset with a token (S1.4d); metadata: revoked sessions.</summary>
    public const string PasswordResetCompleted = "auth.password_reset_completed";

    /// <summary>
    /// A valid reset token was presented for an account that is no longer eligible (S1.4d review): the token is
    /// consumed for good. Entity: the user; metadata: <c>reason</c> (never sent to clients). Unusable tokens and
    /// rejected passwords are not audited.
    /// </summary>
    public const string PasswordResetFailed = "auth.password_reset_failed";

    /// <summary>The user ended one of their own sessions (S1.6a); metadata: <c>sessionId</c>, <c>current</c>.</summary>
    public const string SessionRevoked = "auth.session_revoked";

    /// <summary>The user ended all their other sessions (S1.6a); metadata: <c>keptSessionId</c>, <c>revokedSessions</c>.</summary>
    public const string OtherSessionsRevoked = "auth.other_sessions_revoked";

    /// <summary>
    /// The user changed their password (S1.6c); metadata: <c>revokedSessions</c> (including the replaced current one),
    /// <c>replacedSessionId</c>, <c>newSessionId</c>, <c>superseded</c> (password-reset links).
    /// </summary>
    public const string PasswordChanged = "auth.password_changed";

    /// <summary>The <c>reason</c> stored with <see cref="SignInFailed"/>; never sent to clients.</summary>
    public static string ReasonFor(PasswordSignInFailure failure) => failure switch
    {
        PasswordSignInFailure.UnknownAccount => "unknown_account",
        PasswordSignInFailure.InvalidPassword => "invalid_password",
        PasswordSignInFailure.LockedOut => "locked_out",
        PasswordSignInFailure.AccountInactive => "account_inactive",
        PasswordSignInFailure.EmailNotConfirmed => "email_not_confirmed",
        PasswordSignInFailure.NoPassword => "no_password",
        _ => throw new ArgumentOutOfRangeException(nameof(failure), failure, "Not a failure."),
    };
}
