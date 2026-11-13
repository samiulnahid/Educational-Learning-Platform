namespace LearningPlatform.API.Common.Security.Authentication;

/// <summary>
/// Claim names of the access token (security-zone §5.1). Permissions are never placed in the token;
/// they are resolved on the server for every request.
/// </summary>
public static class AccessTokenClaims
{
    public const string Subject = "sub";
    public const string SessionId = "sid";
    public const string Role = "role";
    public const string AuthenticationMethods = "amr";
    public const string TokenId = "jti";
}

/// <summary>Values of the <c>amr</c> claim.</summary>
public static class AuthenticationMethods
{
    public const string Password = "pwd";

    /// <summary>Password and a second factor (RFC 8176 <c>mfa</c>): every SuperAdmin session (S2.5).</summary>
    public const string MultiFactor = "mfa";

    /// <summary>The <c>amr</c> value of a session.</summary>
    public static string For(bool mfaVerified) => mfaVerified ? MultiFactor : Password;
}

/// <summary>Cookie names (security-zone §5.1). Only the API writes them; JavaScript can never read them.</summary>
public static class AuthCookieNames
{
    /// <summary>The access token (JWT). The bearer handler reads the token only from this cookie.</summary>
    public const string AccessToken = "lp_at";

    /// <summary>The opaque refresh token, sent only to the authentication endpoints.</summary>
    public const string RefreshToken = "lp_rt";

    /// <summary>The path of <see cref="RefreshToken"/>.</summary>
    public const string RefreshTokenPath = "/api/v1/auth";

    /// <summary>
    /// The intermediate two-factor challenge (S2.5-3): an opaque single-use value, valid 5 minutes, sent only to the
    /// two-factor endpoints (<c>/api/v1/auth/2fa/verify</c> and <c>/api/v1/me/2fa/setup</c>, <c>/enable</c>).
    /// </summary>
    public const string TwoFactorChallenge = "lp_2fa";

    /// <summary>The path of <see cref="TwoFactorChallenge"/>: the common prefix of its endpoints.</summary>
    public const string TwoFactorChallengePath = "/api/v1";
}
