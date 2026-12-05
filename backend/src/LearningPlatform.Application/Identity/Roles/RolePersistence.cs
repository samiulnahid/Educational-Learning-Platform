using LearningPlatform.Contracts.Identity;

namespace LearningPlatform.Application.Identity.Roles;

/// <summary>
/// Writes to a role's stored permission mappings (S2.1c, decision I3). Implemented in Infrastructure with EF Core.
/// Every method must run inside <c>ITransactionRunner</c>; the changes are saved with the audit event when the
/// transaction commits. The database accepts only AcademicAdmin and Marketing rows and only delegable permissions
/// (N1, R6), whatever the caller does.
/// </summary>
public interface IRolePermissionRepository
{
    /// <summary>
    /// Takes the role's transaction-scoped advisory lock until the transaction ends (backend-architecture.md section
    /// 8.1.15: no row lock on <c>identity.roles</c>), so concurrent updates of one role run one after another (N3).
    /// <c>false</c> when the role does not exist.
    /// </summary>
    Task<bool> LockRoleAsync(Guid roleId, CancellationToken cancellationToken = default);

    /// <summary>The permission codes currently stored for the role (read after the lock).</summary>
    Task<IReadOnlyList<string>> GetStoredCodesAsync(Guid roleId, CancellationToken cancellationToken = default);

    /// <summary>Stages a new mapping.</summary>
    void Grant(Guid roleId, Guid permissionId);

    /// <summary>Stages the removal of an existing mapping.</summary>
    void Revoke(Guid roleId, Guid permissionId);
}

/// <summary>
/// Read-only role and permission queries (S2.1c). Implemented in Infrastructure with no-tracking, projected EF Core
/// queries; nothing is cached (decision 5).
/// </summary>
public interface IRoleReadQueries
{
    /// <summary>The four roles in their fixed order, each with the permissions it holds now.</summary>
    Task<IReadOnlyList<RoleResponse>> ListRolesAsync(CancellationToken cancellationToken = default);

    /// <summary>The permission catalog from <c>identity.permissions</c>, in catalog order.</summary>
    Task<IReadOnlyList<PermissionResponse>> ListPermissionsAsync(CancellationToken cancellationToken = default);
}
