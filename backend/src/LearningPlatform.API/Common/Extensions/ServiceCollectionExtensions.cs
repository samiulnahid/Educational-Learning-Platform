using System.Text.Json.Serialization;
using Asp.Versioning;
using LearningPlatform.API.Common.Cors;
using LearningPlatform.API.Common.ErrorHandling;
using LearningPlatform.API.Common.Json;
using LearningPlatform.API.Common.Localization;
using LearningPlatform.API.Common.OpenApi;
using LearningPlatform.API.Common.Security;
using LearningPlatform.API.Common.Validation;
using LearningPlatform.Application.Common.Abstractions;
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
            .AddControllers(options => options.Filters.Add<FluentValidationActionFilter>())
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
                options.JsonSerializerOptions.Converters.Add(new NormalizeToNfcJsonConverter());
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

        // Authentication schemes and authorization policies are configured by the Security zone (module S1).
        services.AddAuthentication();
        services.AddAuthorization();

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();

        services.AddHealthChecks().AddInfrastructureHealthChecks();

        return services;
    }
}
