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

        // The role's lock is the lock of its mapping set (N3): a concurrent update of the same role waits here until
        // this transaction ends. Different roles do not block each other. Only AcademicAdmin and Marketing reach this
        // point, so it never takes the SuperAdmin role lock used by the bootstrap and user management. An advisory lock
        // (M1, D2: the API has no UPDATE on identity.roles); roles are never deleted, so the existence check after it
        // stays true until the commit.
        await AdvisoryLocks.LockRoleAsync(db, roleId, cancellationToken);
        return await db.Set<Role>().AnyAsync(role => role.Id == roleId, cancellationToken);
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
