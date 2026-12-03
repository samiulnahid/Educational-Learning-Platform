using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// G1 Email Outbox, slice S2 (backend-architecture.md §8.1.10): the claim (fencing) id, the active-message rule
    /// (decision A: at most one Pending or Claimed message per recipient and kind, stricter than S1's Pending-only rule)
    /// and the indexes of the lease takeover and the expiry sweep. The new unique index is created before the old one is
    /// dropped (and the reverse in <see cref="Down"/>), so the table is never without a uniqueness rule; the migration runs
    /// in one transaction either way.
    /// </summary>
    public partial class Notification_Dispatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "claim_id",
                schema: "notification",
                table: "outbox_messages",
                type: "uuid",
                nullable: true);

            // S1 never claims, so no row is Claimed: every existing row has no lease and now no claim id.
            migrationBuilder.DropCheckConstraint(
                name: "ck_outbox_messages_lease",
                schema: "notification",
                table: "outbox_messages");

            migrationBuilder.AddCheckConstraint(
                name: "ck_outbox_messages_lease",
                schema: "notification",
                table: "outbox_messages",
                sql: "(status = 'Claimed') = (lease_until IS NOT NULL) AND (status = 'Claimed') = (claim_id IS NOT NULL)");

            // Stricter than the index it replaces; with no Claimed rows, existing data cannot violate it (if it ever did,
            // the whole migration would fail and roll back).
            migrationBuilder.CreateIndex(
                name: "ux_outbox_messages_active_per_recipient_kind",
                schema: "notification",
                table: "outbox_messages",
                columns: new[] { "recipient_user_id", "kind" },
                unique: true,
                filter: "status IN ('Pending', 'Claimed')");

            migrationBuilder.DropIndex(
                name: "ux_outbox_messages_pending_per_recipient_kind",
                schema: "notification",
                table: "outbox_messages");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_lease",
                schema: "notification",
                table: "outbox_messages",
                column: "lease_until",
                filter: "status = 'Claimed'");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_expiry",
                schema: "notification",
                table: "outbox_messages",
                column: "expires_at",
                filter: "status IN ('Pending', 'Claimed', 'DeadLettered')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Restores the S1 schema without losing a row. S1 has no dispatcher, so a message still Claimed is first
            // released to Pending (payload and attempts kept): nothing is stranded, and re-applying Up never meets a
            // Claimed row without a claim id. This cannot collide: the active index, still in place here, already allows
            // at most one Pending or Claimed message per recipient and kind. For the same reason the Pending-only index
            // cannot fail. Like the S1 Down, a production rollback after slice S5 needs its own reviewed plan.
            migrationBuilder.Sql(
                """
                UPDATE notification.outbox_messages
                SET status = 'Pending', lease_until = NULL, claim_id = NULL,
                    status_changed_at = GREATEST(now(), status_changed_at)
                WHERE status = 'Claimed';
                """);

            migrationBuilder.CreateIndex(
                name: "ux_outbox_messages_pending_per_recipient_kind",
                schema: "notification",
                table: "outbox_messages",
                columns: new[] { "recipient_user_id", "kind" },
                unique: true,
                filter: "status = 'Pending'");

            migrationBuilder.DropIndex(
                name: "ux_outbox_messages_active_per_recipient_kind",
                schema: "notification",
                table: "outbox_messages");

            migrationBuilder.DropIndex(
                name: "ix_outbox_messages_expiry",
                schema: "notification",
                table: "outbox_messages");

            migrationBuilder.DropIndex(
                name: "ix_outbox_messages_lease",
                schema: "notification",
                table: "outbox_messages");

            migrationBuilder.DropCheckConstraint(
                name: "ck_outbox_messages_lease",
                schema: "notification",
                table: "outbox_messages");

            migrationBuilder.DropColumn(
                name: "claim_id",
                schema: "notification",
                table: "outbox_messages");

            migrationBuilder.AddCheckConstraint(
                name: "ck_outbox_messages_lease",
                schema: "notification",
                table: "outbox_messages",
                sql: "(status = 'Claimed') = (lease_until IS NOT NULL)");
        }
    }
}
