using LearningPlatform.Domain.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Audit;

/// <summary>
/// <c>audit.audit_logs</c> (security-zone §6, §9). Append-only: the trigger created by the
/// <c>Identity_Initial</c> migration rejects UPDATE and DELETE. There is no foreign key to users,
/// so audit rows never depend on, or block changes to, other tables.
/// </summary>
internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_logs", "audit", table => table.HasCheckConstraint(
            "ck_audit_logs_outcome",
            "outcome IN ('Success', 'Failure')"));

        builder.HasKey(log => log.Id);
        builder.Property(log => log.Id).ValueGeneratedNever();
        builder.Property(log => log.Action).HasMaxLength(AuditLog.ActionMaxLength);
        builder.Property(log => log.ActorRole).HasMaxLength(AuditLog.ActorRoleMaxLength);
        builder.Property(log => log.EntityType).HasMaxLength(AuditLog.EntityTypeMaxLength);
        builder.Property(log => log.EntityId).HasMaxLength(AuditLog.EntityIdMaxLength);
        builder.Property(log => log.Outcome).HasConversion<string>().HasMaxLength(20);
        builder.Property(log => log.IpAddress).HasMaxLength(AuditLog.IpAddressMaxLength);
        builder.Property(log => log.UserAgent).HasMaxLength(AuditLog.UserAgentMaxLength);
        builder.Property(log => log.CorrelationId).HasMaxLength(AuditLog.CorrelationIdMaxLength);
        builder.Property(log => log.Changes).HasColumnType("jsonb");
        builder.Property(log => log.Metadata).HasColumnType("jsonb");

        builder.HasIndex(log => log.OccurredAt).IsDescending().HasDatabaseName("ix_audit_logs_occurred_at");
        builder.HasIndex(log => new { log.ActorUserId, log.OccurredAt }).HasDatabaseName("ix_audit_logs_actor_user_id_occurred_at");
        builder.HasIndex(log => new { log.EntityType, log.EntityId }).HasDatabaseName("ix_audit_logs_entity_type_entity_id");
        builder.HasIndex(log => new { log.Action, log.OccurredAt }).HasDatabaseName("ix_audit_logs_action_occurred_at");
    }
}
