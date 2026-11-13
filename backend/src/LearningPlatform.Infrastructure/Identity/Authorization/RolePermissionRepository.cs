using LearningPlatform.Application.Identity.Roles;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Identity.Authorization;

/// <summary>
/// EF Core implementation of <see cref="IRolePermissionRepository"/> (S2.1c). Grants and removals are only staged;
/// they are saved with the audit event when the <c>ITransactionRunner</c> transaction commits.
/// </summary>
internal sealed class RolePermissionRepository(AppDbContext db) : IRolePermissionRepository
{
    public async Task<bool> LockRoleAsync(Guid roleId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();

        // The role row is the lock of its mapping set (N3): a concurrent update of the same role waits here until
        // this transaction ends. Different roles do not block each other. Only AcademicAdmin and Marketing reach this
        // point, so it never takes the SuperAdmin role lock used by the bootstrap and user management.
        var locked = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM identity.roles WHERE id = {roleId} FOR UPDATE")
            .ToListAsync(cancellationToken);
        return locked.Count == 1;
    }

    public async Task<IReadOnlyList<string>> GetStoredCodesAsync(Guid roleId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        return await StoredPermissions.CodesFor(db, roleId).ToListAsync(cancellationToken);
    }

    public void Grant(Guid roleId, Guid permissionId)
    {
        RequireTransaction();
        db.Set<RolePermission>().Add(new RolePermission(roleId, permissionId));
    }

    public void Revoke(Guid roleId, Guid permissionId)
    {
        RequireTransaction();

        // Deleted by its key; the row exists, because it was read under the role lock.
        db.Set<RolePermission>().Remove(new RolePermission(roleId, permissionId));
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Role permission changes must run inside ITransactionRunner.");
        }
    }
}
