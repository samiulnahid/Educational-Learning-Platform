namespace LearningPlatform.Domain.Identity;

/// <summary>
/// Which role a delegable permission may be granted to (per-role delegation policy, owner decision OB-59, 2026-11-19).
/// Reference data seeded by migration from the code catalog; one row per permission and eligible role. A role mapping
/// (<see cref="RolePermission"/>) is accepted only for an existing row, and the database enforces it with a composite
/// foreign key. Only AcademicAdmin and Marketing can be eligible; SuperAdmin holds everything implicitly and Student
/// holds nothing.
/// </summary>
public sealed class PermissionRoleEligibility
{
    private PermissionRoleEligibility()
    {
    }

    public PermissionRoleEligibility(Guid permissionId, Guid roleId)
    {
        if (permissionId == Guid.Empty)
        {
            throw new ArgumentException("An eligibility needs a permission.", nameof(permissionId));
        }

        if (!RolePermission.IsAssignableRole(roleId))
        {
            throw new ArgumentException("Only AcademicAdmin and Marketing can be eligible for a permission.", nameof(roleId));
        }

        PermissionId = permissionId;
        RoleId = roleId;
    }

    public Guid PermissionId { get; private set; }

    public Guid RoleId { get; private set; }
}
