using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Identity.Authorization;

/// <summary>
/// The permission codes stored for a role (S2.1b): <c>identity.role_permissions</c> joined to
/// <c>identity.permissions</c>. Composable, so the per-request session query can include it in its single SQL
/// statement. Never cached (decision 5).
/// </summary>
internal static class StoredPermissions
{
    public static IQueryable<string> CodesFor(AppDbContext db, Guid roleId) =>
        from mapping in db.Set<RolePermission>()
        join permission in db.Set<Permission>() on mapping.PermissionId equals permission.Id
        where mapping.RoleId == roleId
        select permission.Code;
}
