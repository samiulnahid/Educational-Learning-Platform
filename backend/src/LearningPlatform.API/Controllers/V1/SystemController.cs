using System.Reflection;
using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Health;
using LearningPlatform.Contracts.System;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace LearningPlatform.API.Controllers.V1;

/// <summary>
/// Operational information about the API.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/system")]
[AllowAnonymous]
public sealed class SystemController(TimeProvider timeProvider, HealthCheckService healthCheckService) : ApiControllerBase
{
    private static readonly string Version =
        typeof(SystemController).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "unknown";

    /// <summary>
    /// Returns the service name, build version and server time. Used to verify the versioned API is reachable.
    /// </summary>
    [HttpGet("info")]
    [ProducesResponseType<SystemInfoResponse>(StatusCodes.Status200OK)]
    public ActionResult<SystemInfoResponse> GetInfo() =>
        Ok(new SystemInfoResponse("LearningPlatform.API", Version, timeProvider.GetUtcNow()));

    /// <summary>
    /// Runs the dependency checks (the same ones as <c>/health/ready</c>) and returns a sanitized report:
    /// names, states and durations only. Always 200 when the API itself answers; read <c>status</c> for
    /// the result. Infrastructure probes use <c>/health/ready</c>, which returns 503 when unhealthy.
    /// </summary>
    [HttpGet("health")]
    [ProducesResponseType<HealthReportResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<HealthReportResponse>> GetHealth(CancellationToken cancellationToken)
    {
        var report = await healthCheckService.CheckHealthAsync(HealthEndpoints.IsReadinessCheck, cancellationToken);
        return Ok(HealthEndpoints.ToResponse(report));
    }
}
