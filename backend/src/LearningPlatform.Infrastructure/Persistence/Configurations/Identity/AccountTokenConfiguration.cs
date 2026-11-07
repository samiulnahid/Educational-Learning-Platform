using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Identity;

internal sealed class AccountTokenConfiguration : IEntityTypeConfiguration<AccountToken>
{
    public void Configure(EntityTypeBuilder<AccountToken> builder)
    {
        builder.ToTable("account_tokens", "identity", table =>
        {
            table.HasCheckConstraint(
                "ck_account_tokens_purpose",
                "purpose IN ('PasswordReset', 'EmailVerification', 'Invitation')");
            table.HasCheckConstraint(
                "ck_account_tokens_token_hash_length",
                $"octet_length(token_hash) = {TokenHash.Length}");
        });

        builder.HasKey(token => token.Id);
        builder.Property(token => token.Id).ValueGeneratedNever();
        builder.Property(token => token.Purpose).HasConversion<string>().HasMaxLength(30);

        builder.HasIndex(token => token.TokenHash).IsUnique().HasDatabaseName("ux_account_tokens_token_hash");
        builder.HasIndex(token => new { token.UserId, token.Purpose }).HasDatabaseName("ix_account_tokens_user_id_purpose");

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(token => token.UserId)
            .HasConstraintName("fk_account_tokens_users_user_id")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
