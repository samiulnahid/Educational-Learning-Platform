namespace LearningPlatform.Contracts.Identity;

/// <summary>Error codes of the authentication module (security-zone §5).</summary>
public static class AuthErrorCodes
{
    /// <summary>A state-changing request whose <c>Origin</c> (or <c>Referer</c>) is not an allowed frontend.</summary>
    public const string OriginInvalid = "auth.origin_invalid";

    /// <summary>A state-changing request without a valid anti-forgery token for this caller.</summary>
    public const string CsrfInvalid = "auth.csrf_invalid";

    /// <summary>
    /// Every sign-in failure, whatever the cause (unknown email, wrong password, lockout, account status,
    /// unconfirmed email, no password), so the response never reveals which accounts exist (§5.4).
    /// </summary>
    public const string InvalidCredentials = "auth.invalid_credentials";

    /// <summary>
    /// The refresh token or its session cannot be used (missing, unknown, expired, revoked, replayed, or
    /// the account changed). The authentication cookies are cleared; sign in again (approved D-6).
    /// </summary>
    public const string SessionInvalid = "auth.session_invalid";

    /// <summary>
    /// The refresh token was just rotated by a parallel request (another tab). Nothing changed; retry the
    /// original request with the new cookies.
    /// </summary>
    public const string RefreshInProgress = "auth.refresh_in_progress";

    /// <summary>
    /// An account token (password reset; invitation from S1.4e) cannot be used: unknown, malformed, expired,
    /// already used, superseded, of another purpose, or its account is not eligible. Never distinguished (§5.4).
    /// </summary>
    public const string TokenInvalid = "auth.token_invalid";

    /// <summary>
    /// Email delivery is not configured (<c>Email:Delivery = Disabled</c>), so email-dependent requests cannot be
    /// served. Returned for every such request, whatever the account, so it reveals nothing (§5.4).
    /// </summary>
    public const string EmailUnavailable = "auth.email_unavailable";

    /// <summary>
    /// No active session with this id belongs to the signed-in user (404, S1.6a): unknown, another user's,
    /// already revoked or expired. Never distinguished.
    /// </summary>
    public const string SessionNotFound = "auth.session_not_found";

    /// <summary>
    /// The current password given to change the password is not accepted (400, S1.6c). The same answer whatever the
    /// cause (wrong password or a locked-out account), and failures count toward the Identity lockout.
    /// </summary>
    public const string PasswordIncorrect = "auth.password_incorrect";

    /// <summary>
    /// A two-factor or recovery code was not accepted (wrong, malformed, already used in its time step, or a
    /// recovery code that does not exist or was used). <c>400</c>; never says which. S2.5.
    /// </summary>
    public const string TwoFactorInvalid = "auth.two_factor_invalid";

    /// <summary>
    /// The two-factor step cannot continue: the intermediate challenge is missing, expired, already used, for
    /// another step, or the account can no longer sign in. <c>400</c>; sign in again with the password. S2.5.
    /// </summary>
    public const string TwoFactorChallengeInvalid = "auth.two_factor_challenge_invalid";
}
