using LearningPlatform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Identity;

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens", "identity", table => table.HasCheckConstraint(
            "ck_refresh_tokens_token_hash_length",
            $"octet_length(token_hash) = {TokenHash.Length}"));

        builder.HasKey(token => token.Id);
        builder.Property(token => token.Id).ValueGeneratedNever();
        builder.HasIndex(token => token.TokenHash).IsUnique().HasDatabaseName("ux_refresh_tokens_token_hash");

        // The token family: a session's tokens go with it.
        builder.HasOne<Session>()
            .WithMany()
            .HasForeignKey(token => token.SessionId)
            .HasConstraintName("fk_refresh_tokens_sessions_session_id")
            .OnDelete(DeleteBehavior.Cascade);

        // Rotation chain. NO ACTION (checked at the end of the statement), so deleting a whole
        // family through the session cascade succeeds.
        builder.HasOne<RefreshToken>()
            .WithMany()
            .HasForeignKey(token => token.ReplacedById)
            .OnDelete(DeleteBehavior.ClientSetNull);
    }
}
