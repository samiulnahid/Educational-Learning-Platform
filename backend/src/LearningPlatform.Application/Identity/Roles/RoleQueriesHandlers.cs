using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Roles;

/// <summary>
/// Who may manage role permissions (S2.1c, N4, decision 3). The endpoints require <c>roles.manage</c>, which only
/// SuperAdmin holds and which can never be granted (the database rejects it). The handlers check the caller's role
/// again, so a future misconfiguration of the permission policy still grants nothing.
/// </summary>
public static class RoleManagement
{
    public static readonly Error Forbidden =
        Error.Forbidden(ErrorCodes.Forbidden, "You do not have permission to perform this action.");

    public static bool MayManage(string? callerRole) => string.Equals(callerRole, SystemRoles.SuperAdmin, StringComparison.Ordinal);

    /// <summary>
    /// The response for a role, given its stored codes: what the role holds now (<see cref="RolePermissions.Resolve"/>,
    /// the same rule as the per-request authorization) and whether its mapping can be edited.
    /// </summary>
    public static RoleResponse ToResponse(Guid roleId, string roleName, IEnumerable<string> storedCodes) =>
        new(roleId, roleName, RolePermission.IsAssignableRole(roleId), RolePermissions.Resolve(roleName, storedCodes));
}

/// <summary><c>GET /api/v1/roles</c> (S2.1c): the four roles with their current permissions. Not audited (reads are not).</summary>
public sealed class ListRolesHandler(IRoleReadQueries queries, ICurrentUser currentUser)
{
    public async Task<Result<IReadOnlyList<RoleResponse>>> HandleAsync(CancellationToken cancellationToken = default)
    {
        if (!RoleManagement.MayManage(currentUser.Role))
        {
            return RoleManagement.Forbidden;
        }

        return Result<IReadOnlyList<RoleResponse>>.Success(await queries.ListRolesAsync(cancellationToken));
    }
}

/// <summary><c>GET /api/v1/permissions</c> (S2.1c): the permission catalog. Not audited (reads are not).</summary>
public sealed class ListPermissionsHandler(IRoleReadQueries queries, ICurrentUser currentUser)
{
    public async Task<Result<IReadOnlyList<PermissionResponse>>> HandleAsync(CancellationToken cancellationToken = default)
    {
        if (!RoleManagement.MayManage(currentUser.Role))
        {
            return RoleManagement.Forbidden;
        }

        return Result<IReadOnlyList<PermissionResponse>>.Success(await queries.ListPermissionsAsync(cancellationToken));
    }
}
