namespace LearningPlatform.Contracts.Identity;

/// <summary>
/// One of the four fixed roles with the permissions it holds now (S2.1c, <c>GET /roles</c>). SuperAdmin always
/// holds every permission and is not editable (decision 2); AcademicAdmin and Marketing hold their stored
/// permissions and are editable; Student holds none and is not editable. The interface shows translated role names,
/// keyed by <see cref="Name"/>.
/// </summary>
/// <param name="Id">The fixed role id.</param>
/// <param name="Name">Stable role name, e.g. <c>AcademicAdmin</c>; never a user-facing label.</param>
/// <param name="IsEditable">Whether <c>PUT /roles/{id}/permissions</c> accepts this role.</param>
/// <param name="Permissions">Permission codes, in catalog order.</param>
public sealed record RoleResponse(Guid Id, string Name, bool IsEditable, IReadOnlyList<string> Permissions);

/// <summary>
/// One entry of the permission catalog (S2.1c, <c>GET /permissions</c>). The interface shows translated labels,
/// keyed by <see cref="Code"/>.
/// </summary>
/// <param name="Id">The fixed permission id.</param>
/// <param name="Code">Stable identifier, e.g. <c>users.read</c>.</param>
/// <param name="Group">Stable group identifier, e.g. <c>users</c>.</param>
/// <param name="IsDelegable">Whether SuperAdmin may grant it to any role.</param>
/// <param name="DelegableTo">The stable names of the roles SuperAdmin may grant it to (per-role delegation policy,
/// OB-59), in fixed role order: for example <c>["AcademicAdmin"]</c>; empty for a SuperAdmin-only permission.</param>
public sealed record PermissionResponse(Guid Id, string Code, string Group, bool IsDelegable, IReadOnlyList<string> DelegableTo);

/// <summary>The complete new permission set of a role (S2.1c, <c>PUT /roles/{id}/permissions</c>).</summary>
/// <param name="Permissions">Permission codes; an empty list removes every permission.</param>
public sealed record UpdateRolePermissionsRequest(IReadOnlyList<string>? Permissions);
