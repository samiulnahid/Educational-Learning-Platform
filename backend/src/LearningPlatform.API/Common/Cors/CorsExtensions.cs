namespace LearningPlatform.API.Common.Cors;

public static class CorsExtensions
{
    public const string FrontendPolicy = "Frontend";
    public const string AllowedOriginsKey = "Cors:AllowedOrigins";

    /// <summary>
    /// Allows the configured frontend origins (<c>Cors:AllowedOrigins</c>) to call the API with credentials.
    /// Only explicit <c>http(s)://host[:port]</c> origins are accepted; a wildcard or malformed entry
    /// stops the application at startup. Empty entries are ignored, and no origins means no CORS.
    /// </summary>
    public static IServiceCollection AddFrontendCors(this IServiceCollection services, IConfiguration configuration)
    {
        var origins = GetAllowedOrigins(configuration);

        // The same list is the Origin/Referer allowlist for state-changing requests (security-zone §5.2).
        services.AddSingleton(new FrontendOrigins(origins));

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
                // Upload-Offset, Upload-Length and Tus-Resumable: the development fake provider's resumable (tus) video
                // upload answers (L3.2a); the browser's tus client reads them.
                .WithExposedHeaders("X-Correlation-Id", "api-supported-versions", "Location", "Upload-Offset", "Upload-Length", "Tus-Resumable");
        }));

        return services;
    }

    private static string[] GetAllowedOrigins(IConfiguration configuration)
    {
        var configured = configuration.GetSection(AllowedOriginsKey).Get<string[]>() ?? [];
        var origins = configured.Where(o => !string.IsNullOrWhiteSpace(o)).Select(o => o.Trim()).ToArray();

        foreach (var origin in origins)
        {
            if (!IsExplicitOrigin(origin))
            {
                throw new InvalidOperationException(
                    $"Invalid CORS origin '{origin}' in {AllowedOriginsKey}. Use explicit origins such as " +
                    "'http://localhost:15300' (scheme, host and optional port; no path, no wildcard).");
            }
        }

        return origins;
    }

    private static bool IsExplicitOrigin(string origin) =>
        !origin.Contains('*')
        && Uri.TryCreate(origin, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && uri.AbsolutePath == "/"
        && string.IsNullOrEmpty(uri.Query)
        && string.IsNullOrEmpty(uri.Fragment)
        && string.IsNullOrEmpty(uri.UserInfo)
        && !origin.EndsWith('/');
}
