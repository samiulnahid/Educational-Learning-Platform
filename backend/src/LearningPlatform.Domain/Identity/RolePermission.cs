namespace LearningPlatform.Domain.Identity;

/// <summary>
/// A permission granted to a role (security-zone §6; S2.1a). Only AcademicAdmin and Marketing can hold stored
/// mappings: SuperAdmin holds every permission implicitly and is never stored (decision 2), and Student holds none.
/// The database enforces the same rule (R6) and accepts only delegable permissions (N1).
/// </summary>
public sealed class RolePermission
{
    private RolePermission()
    {
    }

    public RolePermission(Guid roleId, Guid permissionId)
    {
        if (!IsAssignableRole(roleId))
        {
            throw new ArgumentException("Only AcademicAdmin and Marketing can hold stored permissions.", nameof(roleId));
        }

        if (permissionId == Guid.Empty)
        {
            throw new ArgumentException("A permission mapping needs a permission.", nameof(permissionId));
        }

        RoleId = roleId;
        PermissionId = permissionId;
    }

    /// <summary>The fixed ids of the roles whose permissions can be stored: AcademicAdmin and Marketing.</summary>
    public static IReadOnlyList<Guid> AssignableRoleIds { get; } = [SystemRoles.AcademicAdminId, SystemRoles.MarketingId];

    public Guid RoleId { get; private set; }

    public Guid PermissionId { get; private set; }

    public static bool IsAssignableRole(Guid roleId) => AssignableRoleIds.Contains(roleId);
}
