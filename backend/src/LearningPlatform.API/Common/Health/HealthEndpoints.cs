using System.Text.Json;
using System.Text.Json.Serialization;
using LearningPlatform.Contracts.System;
using LearningPlatform.Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace LearningPlatform.API.Common.Health;

public static class HealthEndpoints
{
    public const string LivePath = "/health/live";
    public const string ReadyPath = "/health/ready";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// <c>/health/live</c>: the process is running (no dependency checks).
    /// <c>/health/ready</c>: the API can serve traffic (PostgreSQL and Redis reachable); 503 otherwise.
    /// Both are meant for infrastructure probes. Applications use <c>GET /api/v1/system/health</c>.
    /// </summary>
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHealthChecks(LivePath, new HealthCheckOptions
        {
            Predicate = _ => false,
            ResponseWriter = WriteResponseAsync,
        }).AllowAnonymous();

        endpoints.MapHealthChecks(ReadyPath, new HealthCheckOptions
        {
            Predicate = IsReadinessCheck,
            ResponseWriter = WriteResponseAsync,
        }).AllowAnonymous();

        return endpoints;
    }

    /// <summary>
    /// Selects the dependency checks used for readiness (tag <see cref="DependencyInjection.ReadyHealthCheckTag"/>).
    /// </summary>
    public static bool IsReadinessCheck(HealthCheckRegistration check) =>
        check.Tags.Contains(DependencyInjection.ReadyHealthCheckTag);

    /// <summary>
    /// Maps a health report to the public contract. Only names, states and durations are copied;
    /// descriptions, exceptions and data stay in the logs.
    /// </summary>
    public static HealthReportResponse ToResponse(HealthReport report) => new(
        ToState(report.Status),
        Math.Round(report.TotalDuration.TotalMilliseconds, 1),
        report.Entries
            .Select(entry => new HealthCheckResponse(
                entry.Key,
                ToState(entry.Value.Status),
                Math.Round(entry.Value.Duration.TotalMilliseconds, 1)))
            .ToList());

    private static HealthState ToState(HealthStatus status) => status switch
    {
        HealthStatus.Healthy => HealthState.Healthy,
        HealthStatus.Degraded => HealthState.Degraded,
        _ => HealthState.Unhealthy,
    };

    private static Task WriteResponseAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";
        return context.Response.WriteAsync(JsonSerializer.Serialize(ToResponse(report), JsonOptions));
    }
}
