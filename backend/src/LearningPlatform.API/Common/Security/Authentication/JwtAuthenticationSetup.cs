using LearningPlatform.Application.Identity.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace LearningPlatform.API.Common.Security.Authentication;

/// <summary>
/// JWT bearer authentication over the <c>lp_at</c> cookie (security-zone §5.1, decision S1-B).
/// <list type="bullet">
/// <item>The token is read only from the cookie; an <c>Authorization</c> header is never read.</item>
/// <item>HS256 only, with a known <c>kid</c>, the configured issuer and audience, and a lifetime
/// checked against <see cref="TimeProvider"/> with 30 seconds of clock skew.</item>
/// <item>Claim names are kept as issued (<c>sub</c>, <c>sid</c>, <c>role</c>); error details are not
/// sent to clients.</item>
/// <item>Settings are validated when the host starts. Nothing here runs while services are
/// registered, so the bootstrap command mode works without JWT settings.</item>
/// </list>
/// A valid token is accepted only while its session is valid in PostgreSQL (<see cref="SessionCheck"/>).
/// </summary>
public static class JwtAuthenticationSetup
{
    public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    /// <summary>The <c>typ</c> header of our tokens; other token types are rejected.</summary>
    private const string TokenType = "JWT";

    public static IServiceCollection AddJwtCookieAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();
        services.AddSingleton<JwtSigningKeys>();
        services.AddSingleton<IAccessTokenIssuer, JwtAccessTokenIssuer>();
        services.AddSingleton<AuthCookieWriter>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<JwtSigningKeys, IOptions<JwtOptions>, TimeProvider>(Configure);

        return services;
    }

    private static void Configure(JwtBearerOptions bearer, JwtSigningKeys keys, IOptions<JwtOptions> options, TimeProvider timeProvider)
    {
        var settings = options.Value;

        bearer.MapInboundClaims = false;
        bearer.IncludeErrorDetails = false;
        bearer.SaveToken = false;
        bearer.TimeProvider = timeProvider;
        bearer.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = settings.Issuer,
            ValidAudience = settings.Audience,
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKeys = keys.ValidationKeys,
            TryAllIssuerSigningKeys = false,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidTypes = [TokenType],
            NameClaimType = AccessTokenClaims.Subject,
            RoleClaimType = AccessTokenClaims.Role,
            ClockSkew = ClockSkew,
            LifetimeValidator = (notBefore, expires, _, parameters) =>
                IsWithinLifetime(notBefore, expires, timeProvider.GetUtcNow().UtcDateTime, parameters.ClockSkew),
        };
        bearer.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var token = context.Request.Cookies[AuthCookieNames.AccessToken];
                if (string.IsNullOrEmpty(token))
                {
                    // Without the cookie the request is anonymous; the Authorization header is never read.
                    context.NoResult();
                }
                else
                {
                    context.Token = token;
                }

                return Task.CompletedTask;
            },
            OnTokenValidated = SessionCheck.ValidateAsync,
            OnChallenge = SessionCheck.ChallengeAsync,
        };
    }

    internal static bool IsWithinLifetime(DateTime? notBefore, DateTime? expires, DateTime now, TimeSpan clockSkew)
    {
        if (expires is null || (notBefore is { } nbf && nbf > expires.Value))
        {
            return false;
        }

        return (notBefore is null || notBefore.Value <= now + clockSkew) && expires.Value > now - clockSkew;
    }
}
