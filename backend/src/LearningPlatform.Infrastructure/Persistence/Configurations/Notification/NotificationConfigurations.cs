using LearningPlatform.Domain.Notification;
using LearningPlatform.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Notification;

/// <summary>
/// The <c>notification</c> schema (G1 Email Outbox, S1; backend-architecture.md §8.1). One table, the transactional
/// outbox. It stores no recipient address and no plaintext token; the row rules are CHECK constraints. No column has a
/// database default: every value is set by <see cref="OutboxMessage"/>. Writes are explicit SQL
/// (<c>OutboxMessageRepository</c>), never EF change tracking.
/// </summary>
internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public const string Schema = "notification";
    private const int EnumMaxLength = 30;

    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages", Schema, table =>
        {
            table.HasCheckConstraint("ck_outbox_messages_kind", $"kind IN ({In<OutboxMessageKind>()})");
            table.HasCheckConstraint("ck_outbox_messages_status", $"status IN ({In<OutboxMessageStatus>()})");
            table.HasCheckConstraint("ck_outbox_messages_expiry", "expires_at > created_at");
            table.HasCheckConstraint("ck_outbox_messages_status_changed_at", "status_changed_at >= created_at");
            table.HasCheckConstraint("ck_outbox_messages_next_attempt_at", "next_attempt_at >= created_at");
            table.HasCheckConstraint("ck_outbox_messages_attempts", "attempts >= 0");
            // The measured payload is about 160 bytes (a 68-byte envelope plus the Data Protection header, IV, padding
            // and MAC); 512 leaves room for a future algorithm while refusing anything unreasonable.
            table.HasCheckConstraint("ck_outbox_messages_payload_length",
                $"protected_payload IS NULL OR octet_length(protected_payload) BETWEEN 1 AND {OutboxMessage.MaxProtectedPayloadLength}");
            // §8.1.2: pending and claimed messages always carry the payload; sent, cancelled and expired ones never do;
            // a dead letter keeps it only while a re-drive is still possible.
            table.HasCheckConstraint("ck_outbox_messages_payload_by_status",
                "(status IN ('Pending', 'Claimed') AND protected_payload IS NOT NULL) OR "
                + "(status IN ('Sent', 'Cancelled', 'Expired') AND protected_payload IS NULL) OR status = 'DeadLettered'");
            // G1 S2 (M-3): a claimed message, and only a claimed one, has a lease and a claim (fencing) id.
            table.HasCheckConstraint("ck_outbox_messages_lease",
                "(status = 'Claimed') = (lease_until IS NOT NULL) AND (status = 'Claimed') = (claim_id IS NOT NULL)");
        });

        builder.HasKey(message => message.Id);
        builder.Property(message => message.Id).ValueGeneratedNever();
        builder.Property(message => message.Kind).HasConversion<string>().HasMaxLength(EnumMaxLength);
        builder.Property(message => message.Status).HasConversion<string>().HasMaxLength(EnumMaxLength);
        builder.Property(message => message.ProtectedPayload);
        builder.Property(message => message.Version).HasColumnName("xmin").HasColumnType("xid").IsRowVersion();

        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(message => message.RecipientUserId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_outbox_messages_users_recipient_user_id");

        // At most one active (Pending or Claimed) message per recipient and kind (G1 S2, decision A): a newer token's
        // email supersedes the older one, whether it is waiting or being sent, so a released claim can never collide.
        builder.HasIndex(message => new { message.RecipientUserId, message.Kind }).IsUnique()
            .HasFilter("status IN ('Pending', 'Claimed')").HasDatabaseName("ux_outbox_messages_active_per_recipient_kind");
        // Full index for the foreign key: the partial index above cannot serve the parent-row check for other statuses.
        builder.HasIndex(message => message.RecipientUserId).HasDatabaseName("ix_outbox_messages_recipient_user_id");
        // The dispatcher's due query (S2): pending messages by next attempt, with the id as a stable tie-breaker.
        builder.HasIndex(message => new { message.NextAttemptAt, message.Id })
            .HasFilter("status = 'Pending'").HasDatabaseName("ix_outbox_messages_due");
        // G1 S2: claims whose lease has run out (takeover, the attempt limit and the sweep).
        builder.HasIndex(message => message.LeaseUntil)
            .HasFilter("status = 'Claimed'").HasDatabaseName("ix_outbox_messages_lease");
        // G1 S2 (M-2): the expiry sweep over the states that still hold a payload.
        builder.HasIndex(message => message.ExpiresAt)
            .HasFilter("status IN ('Pending', 'Claimed', 'DeadLettered')").HasDatabaseName("ix_outbox_messages_expiry");
    }

    private static string In<TEnum>() where TEnum : struct, Enum =>
        string.Join(", ", Enum.GetNames<TEnum>().Select(name => $"'{name}'"));
}
