namespace LearningPlatform.API.Common.Cors;

public static class CorsExtensions
{
    public const string FrontendPolicy = "Frontend";

    /// <summary>
    /// Allows the configured frontend origins (<c>Cors:AllowedOrigins</c>) to call the API with credentials.
    /// </summary>
    public static IServiceCollection AddFrontendCors(this IServiceCollection services, IConfiguration configuration)
    {
        var origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

        services.AddCors(options => options.AddPolicy(FrontendPolicy, policy =>
        {
            if (origins.Length == 0)
            {
                return;
            }

            policy
                .WithOrigins(origins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials()
                .WithExposedHeaders("X-Correlation-Id", "api-supported-versions", "Location");
        }));

        return services;
    }
}
