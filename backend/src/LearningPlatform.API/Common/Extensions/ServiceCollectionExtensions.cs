using System.Text.Json.Serialization;
using Asp.Versioning;
using LearningPlatform.API.Common.Cors;
using LearningPlatform.API.Common.ErrorHandling;
using LearningPlatform.API.Common.Json;
using LearningPlatform.API.Common.Localization;
using LearningPlatform.API.Common.Middleware;
using LearningPlatform.API.Common.OpenApi;
using LearningPlatform.API.Common.RateLimiting;
using LearningPlatform.API.Common.Security;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.API.Common.Security.Csrf;
using LearningPlatform.API.Common.Validation;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Infrastructure;

namespace LearningPlatform.API.Common.Extensions;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers HTTP-layer services: controllers, versioning, OpenAPI, ProblemDetails, CORS, health checks.
    /// </summary>
    public static IServiceCollection AddApiServices(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddControllers(options =>
            {
                options.Filters.Add<FluentValidationActionFilter>();
                // S1.8: controller errors are application/problem+json, like every other error response.
                // An instance, so its own Order applies (Add<T>() would wrap it in a factory with order 0, and
                // [Produces] on the controller would then run after it).
                options.Filters.Add(new ProblemDetailsContentTypeFilter());
            })
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
                options.JsonSerializerOptions.Converters.Add(new NormalizeToNfcJsonConverter());
                // S1.8: an unreadable body gets the generic model-binding message, never System.Text.Json's exception
                // text (positions, expected tokens, CLR type names).
                options.AllowInputFormatterExceptionMessages = false;
            });

        services.AddApiLocalization(configuration);

        services
            .AddApiVersioning(options =>
            {
                options.DefaultApiVersion = new ApiVersion(1, 0);
                options.ReportApiVersions = true;
                options.ApiVersionReader = new UrlSegmentApiVersionReader();
            })
            .AddMvc()
            .AddApiExplorer(options =>
            {
                options.GroupNameFormat = "'v'VVV";
                options.SubstituteApiVersionInUrl = true;
            });

        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen();
        services.ConfigureOptions<ConfigureSwaggerOptions>();

        services.AddProblemDetails(options => options.CustomizeProblemDetails = ProblemDetailsEnricher.Enrich);
        services.AddExceptionHandler<GlobalExceptionHandler>();

        services.AddFrontendCors(configuration);
        services.AddTrustedProxies(configuration);

        // S2.7 (owner decision D4): HSTS for one year, without includeSubDomains or preload (not decided yet).
        // UseHsts adds it outside Development, on HTTPS requests to hosts other than localhost.
        services.AddHsts(options =>
        {
            options.MaxAge = HstsMaxAge;
            options.IncludeSubDomains = false;
            options.Preload = false;
        });

        // Security zone (S1.3): JWT in the lp_at cookie, secure-by-default authorization.
        services.AddJwtCookieAuthentication(configuration);
        services.AddApiAuthorization();
        services.AddCsrfProtection(configuration);
        services.AddApiRateLimiting(configuration);

        services.AddHttpContextAccessor();
        // L3.1 review L1: secret route values ([SensitiveRouteValue]) never reach a log event (Serilog reads enrichers
        // from the services); see SensitiveRouteValueMiddleware for the request path itself.
        services.AddSingleton<Serilog.Core.ILogEventEnricher, SensitiveRouteValueLogEnricher>();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddScoped<IRequestContext, HttpRequestContext>();
        services.AddScoped<ICurrentUserProfile, HttpCurrentUserProfile>();

        services.AddHealthChecks().AddInfrastructureHealthChecks();

        // S2.1b (R5): the stored permission catalog must match the code catalog, or the API does not start.
        services.AddPermissionCatalogStartupCheck();

        // C.1b: a new Student academic cache generation at startup (data changed outside the API is never served stale).
        services.AddCacheGenerationStartupRotation();

        return services;
    }

    /// <summary>The HSTS lifetime (S2.7, D4): one year.</summary>
    public static readonly TimeSpan HstsMaxAge = TimeSpan.FromDays(365);
}
