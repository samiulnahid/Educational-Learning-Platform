using LearningPlatform.API.Common.Security.Authentication;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Extensions.Options;

namespace LearningPlatform.API.Common.Security.Csrf;

/// <summary>
/// ASP.NET Core Antiforgery for cookie authentication (security-zone §5.2). Tokens are protected by
/// the shared Data Protection key ring, so every API instance accepts them.
/// </summary>
public static class CsrfSetup
{
    /// <summary>Request header carrying the token.</summary>
    public const string HeaderName = "X-CSRF-TOKEN";

    /// <summary>The antiforgery cookie (cookie token): <c>HttpOnly</c>, <c>SameSite=Strict</c>, host-only.</summary>
    public const string CookieName = "lp_csrf";

    public static IServiceCollection AddCsrfProtection(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AuthCookieOptions>()
            .Bind(configuration.GetSection(AuthCookieOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<AuthCookieOptions>, AuthCookieOptionsValidator>();

        services.AddAntiforgery();
        services.AddOptions<AntiforgeryOptions>().Configure<IOptions<AuthCookieOptions>>((antiforgery, cookies) =>
        {
            antiforgery.HeaderName = HeaderName;
            antiforgery.Cookie.Name = CookieName;
            antiforgery.Cookie.HttpOnly = true;
            antiforgery.Cookie.SameSite = SameSiteMode.Strict;
            antiforgery.Cookie.Path = "/";
            antiforgery.Cookie.IsEssential = true;
            antiforgery.Cookie.SecurePolicy = cookies.Value.Secure ? CookieSecurePolicy.Always : CookieSecurePolicy.None;

            // Antiforgery would otherwise add its own "X-Frame-Options: SAMEORIGIN" when it issues tokens, and
            // SecurityHeadersMiddleware never overrides a header that is already set: the approved DENY comes from there.
            antiforgery.SuppressXFrameOptionsHeader = true;
        });

        return services;
    }
}
