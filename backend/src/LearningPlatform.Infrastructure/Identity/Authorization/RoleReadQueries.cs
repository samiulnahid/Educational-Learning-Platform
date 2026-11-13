using LearningPlatform.Application.Identity.Roles;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Identity.Authorization;

/// <summary>
/// EF Core implementation of <see cref="IRoleReadQueries"/> (S2.1c): no tracking, projected, one SQL statement per
/// call, never cached (decision 5). Role ids and permission ids are fixed and ordered, so ordering by id gives the
/// fixed role order and the catalog order.
/// </summary>
internal sealed class RoleReadQueries(AppDbContext db) : IRoleReadQueries
{
    public async Task<IReadOnlyList<RoleResponse>> ListRolesAsync(CancellationToken cancellationToken = default)
    {
        // Same join as StoredPermissions.CodesFor, written inline so EF translates it into the same statement.
        var rows = await db.Set<Role>()
            .AsNoTracking()
            .OrderBy(role => role.Id)
            .Select(role => new
            {
                role.Id,
                role.Name,
                StoredCodes = (
                        from mapping in db.Set<RolePermission>()
                        join permission in db.Set<Permission>() on mapping.PermissionId equals permission.Id
                        where mapping.RoleId == role.Id
                        select permission.Code)
                    .ToList(),
            })
            .ToListAsync(cancellationToken);
        return rows.Select(row => RoleManagement.ToResponse(row.Id, row.Name, row.StoredCodes)).ToArray();
    }

    public async Task<IReadOnlyList<PermissionResponse>> ListPermissionsAsync(CancellationToken cancellationToken = default) =>
        await db.Set<Permission>()
            .AsNoTracking()
            .OrderBy(permission => permission.Id)
            .Select(permission => new PermissionResponse(permission.Id, permission.Code, permission.Group, permission.IsDelegable))
            .ToListAsync(cancellationToken);
}
