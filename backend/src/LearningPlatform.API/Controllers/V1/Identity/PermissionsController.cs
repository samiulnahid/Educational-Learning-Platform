using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Identity.Roles;
using LearningPlatform.Contracts.Identity;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Identity;

/// <summary>The permission catalog (SZ-03, S2.1c). Requires <c>roles.manage</c> (N4).</summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/permissions")]
public sealed class PermissionsController : ApiControllerBase
{
    /// <summary>
    /// Every permission in catalog order with its stable code, group and whether SuperAdmin may grant it to
    /// AcademicAdmin or Marketing. Labels are translated by the interface, keyed by the code. Requires
    /// <c>roles.manage</c>.
    /// </summary>
    [HttpGet]
    [RequirePermission(Permissions.RolesManage)]
    [ProducesResponseType<IReadOnlyList<PermissionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<PermissionResponse>>> ListPermissions(
        [FromServices] ListPermissionsHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.HandleAsync(cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
