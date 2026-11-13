using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Identity;

/// <summary>
/// <c>identity.permissions</c> (S2.1a): the fixed catalog, seeded from <see cref="Permissions.Catalog"/>.
/// The unique key (<c>id</c>, <c>is_delegable</c>) is the target of the role mappings' composite foreign key, so a
/// mapping can only ever reference a delegable permission (decision N1).
/// </summary>
internal sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("permissions", "identity");

        builder.HasKey(permission => permission.Id);
        builder.Property(permission => permission.Id).ValueGeneratedNever();
        builder.Property(permission => permission.Code).HasMaxLength(Permission.CodeMaxLength);
        builder.Property(permission => permission.Group).HasMaxLength(Permission.GroupMaxLength);
        builder.Property(permission => permission.Description).HasMaxLength(Permission.DescriptionMaxLength);
        builder.HasIndex(permission => permission.Code).IsUnique().HasDatabaseName("ux_permissions_code");

        // Referenced by role_permissions (permission_id, is_delegable). As part of a key, is_delegable cannot be
        // changed through EF: a change of classification is a reviewed migration (R1).
        builder.HasAlternateKey(permission => new { permission.Id, permission.IsDelegable })
            .HasName("ux_permissions_id_is_delegable");

        // The fixed catalog (reference data with fixed ids, R7).
        builder.HasData(Permissions.Catalog.Select(entry => new
        {
            entry.Id,
            entry.Code,
            entry.Group,
            entry.IsDelegable,
            entry.Description,
        }));
    }
}
