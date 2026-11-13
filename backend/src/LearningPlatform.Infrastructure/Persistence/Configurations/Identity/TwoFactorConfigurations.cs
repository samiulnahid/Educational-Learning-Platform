using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Identity;

/// <summary>
/// <c>identity.two_factor_challenges</c> (S2.5, migration M2): the intermediate state after a correct SuperAdmin password.
/// Only the SHA-256 of the value is stored (unique), with the security-stamp hash at issue time and, during enrollment,
/// the Data Protection payload of the pending secret. Constraints keep the purpose, the hash lengths, the 5-minute bound
/// and "pending secret only for setup" true also against direct SQL.
/// </summary>
internal sealed class TwoFactorChallengeConfiguration : IEntityTypeConfiguration<TwoFactorChallenge>
{
    public void Configure(EntityTypeBuilder<TwoFactorChallenge> builder)
    {
        builder.ToTable("two_factor_challenges", "identity", table =>
        {
            table.HasCheckConstraint("ck_two_factor_challenges_purpose", "purpose IN ('Verify', 'Setup')");
            table.HasCheckConstraint("ck_two_factor_challenges_token_hash_length", $"octet_length(token_hash) = {TokenHash.Length}");
            table.HasCheckConstraint(
                "ck_two_factor_challenges_security_stamp_hash_length",
                $"octet_length(security_stamp_hash) = {TokenHash.Length}");
            table.HasCheckConstraint(
                "ck_two_factor_challenges_lifetime",
                $"expires_at > created_at AND expires_at <= created_at + interval '{(int)TwoFactorPolicy.ChallengeLifetime.TotalSeconds} seconds'");
            table.HasCheckConstraint(
                "ck_two_factor_challenges_pending_secret",
                "pending_secret IS NULL OR purpose = 'Setup'");
        });

        builder.HasKey(challenge => challenge.Id);
        builder.Property(challenge => challenge.Id).ValueGeneratedNever();
        builder.Property(challenge => challenge.Purpose).HasConversion<string>().HasMaxLength(20);
        builder.Property(challenge => challenge.TokenHash).IsRequired();
        builder.Property(challenge => challenge.SecurityStampHash).IsRequired();
        builder.Property(challenge => challenge.PendingSecret).HasMaxLength(TwoFactorChallenge.PendingSecretMaxLength);

        builder.HasIndex(challenge => challenge.TokenHash).IsUnique().HasDatabaseName("ux_two_factor_challenges_token_hash");

        // A user's unconsumed challenges (superseded by a new sign-in, a stamp change or the break-glass reset).
        builder.HasIndex(challenge => challenge.UserId)
            .HasDatabaseName("ix_two_factor_challenges_user_id")
            .HasFilter("consumed_at IS NULL");

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(challenge => challenge.UserId)
            .HasConstraintName("fk_two_factor_challenges_users_user_id")
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>
/// <c>identity.recovery_codes</c> (S2.5, migration M2; security-zone §6): SHA-256 hashes of a SuperAdmin's one-time
/// recovery codes, never the codes. Unique hashes; the unused codes of a user are found through a partial index.
/// </summary>
internal sealed class RecoveryCodeConfiguration : IEntityTypeConfiguration<RecoveryCode>
{
    public void Configure(EntityTypeBuilder<RecoveryCode> builder)
    {
        builder.ToTable("recovery_codes", "identity", table =>
            table.HasCheckConstraint("ck_recovery_codes_code_hash_length", $"octet_length(code_hash) = {TokenHash.Length}"));

        builder.HasKey(code => code.Id);
        builder.Property(code => code.Id).ValueGeneratedNever();
        builder.Property(code => code.CodeHash).IsRequired();

        builder.HasIndex(code => code.CodeHash).IsUnique().HasDatabaseName("ux_recovery_codes_code_hash");
        builder.HasIndex(code => code.UserId)
            .HasDatabaseName("ix_recovery_codes_user_id")
            .HasFilter("consumed_at IS NULL");

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(code => code.UserId)
            .HasConstraintName("fk_recovery_codes_users_user_id")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
