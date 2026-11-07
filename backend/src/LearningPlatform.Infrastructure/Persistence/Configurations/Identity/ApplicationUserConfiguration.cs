using LearningPlatform.Domain.Identity;
using LearningPlatform.Domain.Platform;
using LearningPlatform.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Identity;

/// <summary>
/// <c>identity.users</c>: Identity's user columns plus the platform's own (security-zone §6).
/// Runs after Identity's base mapping, so it renames the table and replaces Identity's indexes.
/// </summary>
internal sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.ToTable("users", "identity", table => table.HasCheckConstraint(
            "ck_users_status",
            "status IN ('Active', 'Suspended', 'Blocked', 'Disabled')"));

        builder.Property(user => user.Id).ValueGeneratedNever();
        builder.Property(user => user.Email).HasMaxLength(ApplicationUser.EmailMaxLength);
        builder.Property(user => user.NormalizedEmail).HasMaxLength(ApplicationUser.EmailMaxLength);
        builder.Property(user => user.UserName).HasMaxLength(ApplicationUser.EmailMaxLength);
        builder.Property(user => user.NormalizedUserName).HasMaxLength(ApplicationUser.EmailMaxLength);
        builder.Property(user => user.FullName).HasMaxLength(ApplicationUser.FullNameMaxLength);
        builder.Property(user => user.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(user => user.StatusReason).HasMaxLength(ApplicationUser.StatusReasonMaxLength);
        builder.Property(user => user.PreferredLanguageCode).HasMaxLength(Language.CodeMaxLength);

        // Pinned to the applied schema (Identity_Initial: text). Identity only adds a length when its
        // services are registered, so the mapping would otherwise depend on DI. Unused in S1 (D18).
        IdentityColumnMapping.KeepUnboundedText(builder.Property(user => user.PhoneNumber));

        // Identity creates "EmailIndex" (not unique) and "UserNameIndex". The email is the login
        // identifier, so both become unique among accounts that are not deleted.
        builder.HasIndex(user => user.NormalizedEmail)
            .HasDatabaseName("ux_users_normalized_email")
            .IsUnique()
            .HasFilter("is_deleted = false");
        builder.HasIndex(user => user.NormalizedUserName)
            .HasDatabaseName("ux_users_normalized_user_name")
            .IsUnique()
            .HasFilter("is_deleted = false");

        builder.HasOne<Role>()
            .WithMany()
            .HasForeignKey(user => user.RoleId)
            .HasConstraintName("fk_users_roles_role_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Language>()
            .WithMany()
            .HasForeignKey(user => user.PreferredLanguageCode)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
