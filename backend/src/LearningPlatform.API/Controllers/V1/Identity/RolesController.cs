using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Identity.Roles;
using LearningPlatform.Application.Identity.Roles.UpdateRolePermissions;
using LearningPlatform.Contracts.Identity;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Identity;

/// <summary>
/// Role permission management (SZ-03, S2.1c; security-zone §2c, §7). Every endpoint requires <c>roles.manage</c>,
/// which only SuperAdmin holds and which can never be granted (N4, decision 3). The four roles are fixed: roles are
/// never created, renamed or deleted. Only the permissions of AcademicAdmin and Marketing can be changed.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/roles")]
public sealed class RolesController : ApiControllerBase
{
    /// <summary>
    /// The four roles in their fixed order with the permissions each holds now: SuperAdmin all (not editable),
    /// AcademicAdmin and Marketing their stored permissions (editable), Student none (not editable). Requires
    /// <c>roles.manage</c>.
    /// </summary>
    [HttpGet]
    [RequirePermission(Permissions.RolesManage)]
    [ProducesResponseType<IReadOnlyList<RoleResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<RoleResponse>>> ListRoles(
        [FromServices] ListRolesHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.HandleAsync(cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }

    /// <summary>
    /// Replaces the complete permission set of AcademicAdmin or Marketing (N3). <c>200</c> with the role and the
    /// permissions it holds now, also when nothing changed (then nothing is written or audited, R4). A change is
    /// audited as <c>identity.role_permissions_changed</c> with the added and removed codes, in the same transaction,
    /// and applies on the role's next request. <c>400 validation.failed</c> for a missing list, an unknown code or a
    /// duplicate; <c>403</c> without <c>roles.manage</c>; <c>404 identity.role.not_found</c>;
    /// <c>422 identity.role.superadmin_protected</c>, <c>identity.role.not_editable</c> (Student),
    /// <c>identity.role.permission_not_delegable</c> (a SuperAdmin-only permission) or
    /// <c>identity.role.permission_not_delegable_to_role</c> (a permission the per-role delegation policy does not allow
    /// for this role, OB-59: for example <c>academic.manage</c> for Marketing). Requires a frontend Origin and a CSRF
    /// token.
    /// </summary>
    [HttpPut("{id:guid}/permissions")]
    [RequirePermission(Permissions.RolesManage)]
    [ProducesResponseType<RoleResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<RoleResponse>> UpdatePermissions(
        Guid id,
        UpdateRolePermissionsRequest request,
        [FromServices] UpdateRolePermissionsHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.HandleAsync(id, request, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
