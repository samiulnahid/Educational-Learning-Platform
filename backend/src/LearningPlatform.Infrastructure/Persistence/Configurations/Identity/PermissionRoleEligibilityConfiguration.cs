using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Identity;

/// <summary>
/// <c>identity.permission_role_eligibility</c> (per-role delegation policy, owner decision OB-59, 2026-11-19): which
/// role each delegable permission may be granted to, seeded from <see cref="Permissions.Catalog"/>. The database itself
/// enforces the policy, also against direct SQL:
/// <list type="bullet">
/// <item>only AcademicAdmin and Marketing can be eligible (check constraint);</item>
/// <item>every row references an existing permission and role;</item>
/// <item><c>role_permissions</c> references (<c>permission_id</c>, <c>role_id</c>) of this table through a composite
/// foreign key (<see cref="RolePermissionConfiguration"/>), so a grant the policy does not allow cannot be stored.</item>
/// </list>
/// </summary>
internal sealed class PermissionRoleEligibilityConfiguration : IEntityTypeConfiguration<PermissionRoleEligibility>
{
    public void Configure(EntityTypeBuilder<PermissionRoleEligibility> builder)
    {
        builder.ToTable("permission_role_eligibility", "identity", table => table.HasCheckConstraint(
            "ck_permission_role_eligibility_role_id",
            $"role_id IN ('{SystemRoles.AcademicAdminId}', '{SystemRoles.MarketingId}')"));

        builder.HasKey(eligibility => new { eligibility.PermissionId, eligibility.RoleId })
            .HasName("pk_permission_role_eligibility");

        builder.HasOne<Permission>()
            .WithMany()
            .HasForeignKey(eligibility => eligibility.PermissionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_permission_role_eligibility_permissions_permission_id");

        builder.HasOne<Role>()
            .WithMany()
            .HasForeignKey(eligibility => eligibility.RoleId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_permission_role_eligibility_roles_role_id");

        // The fixed policy (reference data, OB-59): one row per catalog entry and eligible role.
        builder.HasData(Permissions.Catalog
            .SelectMany(entry => entry.DelegableTo.Select(roleId => new { PermissionId = entry.Id, RoleId = roleId })));
    }
}
