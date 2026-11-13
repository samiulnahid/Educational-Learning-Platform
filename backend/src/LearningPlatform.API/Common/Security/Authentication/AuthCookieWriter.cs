using LearningPlatform.Application.Identity.Authentication;
using Microsoft.Extensions.Options;

namespace LearningPlatform.API.Common.Security.Authentication;

/// <summary>
/// Writes the session cookies with the approved attributes (security-zone §5.1). Both are
/// <c>HttpOnly</c> (never readable by JavaScript), <c>Secure</c> outside Development, host-only unless
/// <c>Auth:Cookies:Domain</c> is set:
/// <list type="bullet">
/// <item><c>lp_at</c>: the access token, <c>SameSite=Lax</c>, <c>Path=/</c>, <c>Max-Age</c> = token lifetime.</item>
/// <item><c>lp_rt</c>: the refresh token, <c>SameSite=Strict</c>, <c>Path=/api/v1/auth</c>, <c>Max-Age</c> = session lifetime.</item>
/// </list>
/// </summary>
public sealed class AuthCookieWriter(IOptions<AuthCookieOptions> options, TimeProvider timeProvider)
{
    public void WriteSession(HttpResponse response, AccessToken accessToken, string refreshToken, DateTimeOffset refreshTokenExpiresAt)
    {
        var now = timeProvider.GetUtcNow();
        response.Cookies.Append(AuthCookieNames.AccessToken, accessToken.Value, Create("/", SameSiteMode.Lax, accessToken.ExpiresAt - now));
        response.Cookies.Append(AuthCookieNames.RefreshToken, refreshToken, Create(AuthCookieNames.RefreshTokenPath, SameSiteMode.Strict, refreshTokenExpiresAt - now));
    }

    /// <summary>
    /// Writes the intermediate two-factor challenge (S2.5-3): <c>HttpOnly</c>, <c>Secure</c> as every auth cookie (§5.1),
    /// <c>SameSite=Strict</c>, <c>Path=/api/v1</c>, <c>Max-Age</c> = the time left until the challenge expires.
    /// </summary>
    public void WriteTwoFactorChallenge(HttpResponse response, string value, DateTimeOffset expiresAt) =>
        response.Cookies.Append(
            AuthCookieNames.TwoFactorChallenge,
            value,
            Create(AuthCookieNames.TwoFactorChallengePath, SameSiteMode.Strict, expiresAt - timeProvider.GetUtcNow()));

    /// <summary>Removes the two-factor challenge cookie.</summary>
    public void ClearTwoFactorChallenge(HttpResponse response) =>
        response.Cookies.Delete(
            AuthCookieNames.TwoFactorChallenge,
            Create(AuthCookieNames.TwoFactorChallengePath, SameSiteMode.Strict, TimeSpan.Zero));

    /// <summary>
    /// Removes both session cookies (same name, path, domain and attributes, already expired), so the
    /// browser deletes them.
    /// </summary>
    public void ClearSession(HttpResponse response)
    {
        response.Cookies.Delete(AuthCookieNames.AccessToken, Create("/", SameSiteMode.Lax, TimeSpan.Zero));
        response.Cookies.Delete(AuthCookieNames.RefreshToken, Create(AuthCookieNames.RefreshTokenPath, SameSiteMode.Strict, TimeSpan.Zero));
    }

    private CookieOptions Create(string path, SameSiteMode sameSite, TimeSpan maxAge) => new()
    {
        HttpOnly = true,
        Secure = options.Value.Secure,
        SameSite = sameSite,
        Path = path,
        Domain = string.IsNullOrWhiteSpace(options.Value.Domain) ? null : options.Value.Domain,
        // Whole seconds, rounded up: the remaining lifetime is a fraction of a second short of the full one.
        MaxAge = maxAge > TimeSpan.Zero ? TimeSpan.FromSeconds(Math.Ceiling(maxAge.TotalSeconds)) : TimeSpan.Zero,
        IsEssential = true,
    };
}
