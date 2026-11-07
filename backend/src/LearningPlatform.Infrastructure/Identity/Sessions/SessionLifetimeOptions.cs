using LearningPlatform.Application.Identity.Authentication;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LearningPlatform.Infrastructure.Identity.Sessions;

/// <summary>
/// Section <c>Auth</c>: the sliding session lifetime (D15, 14 days) and the refresh-token reuse grace
/// period (<c>Auth:Refresh:ReuseGraceSeconds</c>, 10 s). Registered for every host (API and Worker),
/// because the authentication use cases are part of the shared Application layer.
/// </summary>
public sealed class SessionLifetimeOptions
{
    public const string SectionName = "Auth";

    public int RefreshTokenDays { get; set; } = 14;

    public RefreshOptions Refresh { get; set; } = new();

    public sealed class RefreshOptions
    {
        public int ReuseGraceSeconds { get; set; } = 10;
    }

    internal static void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SessionLifetimeOptions>()
            .Bind(configuration.GetSection(SectionName))
            .Validate(options => options.RefreshTokenDays is >= 1 and <= 90, "Auth:RefreshTokenDays must be between 1 and 90.")
            .Validate(options => options.Refresh.ReuseGraceSeconds is >= 0 and <= 60, "Auth:Refresh:ReuseGraceSeconds must be between 0 and 60.")
            .ValidateOnStart();
        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IOptions<SessionLifetimeOptions>>().Value;
            return new AuthenticationSettings(
                TimeSpan.FromDays(options.RefreshTokenDays),
                TimeSpan.FromSeconds(options.Refresh.ReuseGraceSeconds));
        });
    }
}
