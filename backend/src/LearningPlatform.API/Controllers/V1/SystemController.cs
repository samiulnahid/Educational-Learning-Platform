using System.Reflection;
using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.Contracts.System;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1;

/// <summary>
/// Operational information about the API.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/system")]
[AllowAnonymous]
public sealed class SystemController(TimeProvider timeProvider) : ApiControllerBase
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
}
