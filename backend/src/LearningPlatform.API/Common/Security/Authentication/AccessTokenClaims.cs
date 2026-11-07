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
}
