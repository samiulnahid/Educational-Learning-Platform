using LearningPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Identity;

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("roles", "identity");

        builder.HasKey(role => role.Id);
        builder.Property(role => role.Id).ValueGeneratedNever();
        builder.Property(role => role.Name).HasMaxLength(Role.NameMaxLength);
        builder.Property(role => role.Description).HasMaxLength(Role.DescriptionMaxLength);
        builder.HasIndex(role => role.Name).IsUnique().HasDatabaseName("ux_roles_name");

        // The four fixed system roles (reference data, decision D12).
        builder.HasData(SystemRoles.All.Select(role => new { role.Id, role.Name, role.Description }));
    }
}
