using LearningPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Identity;

/// <summary>
/// <c>identity.role_permissions</c> (S2.1a). The database itself guarantees the approved rules, also against
/// direct SQL:
/// <list type="bullet">
/// <item>R6: only AcademicAdmin and Marketing rows (check constraint), so never SuperAdmin (decision 2) or Student;</item>
/// <item>N1: only delegable permissions. <c>is_delegable</c> is a generated column that is always <c>true</c>, and
/// the composite foreign key (<c>permission_id</c>, <c>is_delegable</c>) references
/// (<c>permissions.id</c>, <c>permissions.is_delegable</c>), so a non-delegable permission cannot be referenced.</item>
/// <item>OB-59 (per-role delegation policy): the composite foreign key (<c>permission_id</c>, <c>role_id</c>)
/// references <c>permission_role_eligibility</c>, so a permission can be stored only for a role the policy allows
/// (for example, never <c>academic.manage</c> for Marketing).</item>
/// </list>
/// </summary>
internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    /// <summary>Database-only column; not part of the domain model.</summary>
    internal const string IsDelegableColumn = "IsDelegable";

    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("role_permissions", "identity", table => table.HasCheckConstraint(
            "ck_role_permissions_role_id",
            $"role_id IN ('{SystemRoles.AcademicAdminId}', '{SystemRoles.MarketingId}')"));

        builder.HasKey(mapping => new { mapping.RoleId, mapping.PermissionId }).HasName("pk_role_permissions");

        // Always true and never written by the application or by SQL (GENERATED ALWAYS ... STORED).
        builder.Property<bool>(IsDelegableColumn).HasComputedColumnSql("true", stored: true);

        builder.HasOne<Role>()
            .WithMany()
            .HasForeignKey(mapping => mapping.RoleId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_role_permissions_roles_role_id");

        builder.HasOne<Permission>()
            .WithMany()
            .HasForeignKey(nameof(RolePermission.PermissionId), IsDelegableColumn)
            .HasPrincipalKey(permission => new { permission.Id, permission.IsDelegable })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_role_permissions_permissions_delegable");

        builder.HasOne<PermissionRoleEligibility>()
            .WithMany()
            .HasForeignKey(mapping => new { mapping.PermissionId, mapping.RoleId })
            .HasPrincipalKey(eligibility => new { eligibility.PermissionId, eligibility.RoleId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_role_permissions_permission_role_eligibility");
    }
}
