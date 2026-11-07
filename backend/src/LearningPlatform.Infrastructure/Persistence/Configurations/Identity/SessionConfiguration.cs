using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Identity;

internal sealed class SessionConfiguration : IEntityTypeConfiguration<Session>
{
    public void Configure(EntityTypeBuilder<Session> builder)
    {
        // SHA-256 of the user's security stamp at sign-in (migration Identity_SessionSecurityStamp, D-1).
        builder.ToTable("sessions", "identity", table => table.HasCheckConstraint(
            "ck_sessions_security_stamp_hash_length",
            $"octet_length(security_stamp_hash) = {TokenHash.Length}"));

        builder.HasKey(session => session.Id);
        builder.Property(session => session.Id).ValueGeneratedNever();
        builder.Property(session => session.SecurityStampHash).IsRequired();
        builder.Property(session => session.IpAddress).HasMaxLength(Session.IpAddressMaxLength);
        builder.Property(session => session.UserAgent).HasMaxLength(Session.UserAgentMaxLength);
        builder.Property(session => session.RevokedReason).HasMaxLength(Session.RevokedReasonMaxLength);

        // Active sessions of a user ("sign out other sessions", status changes).
        builder.HasIndex(session => session.UserId)
            .HasDatabaseName("ix_sessions_user_id")
            .HasFilter("revoked_at IS NULL");

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(session => session.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
