using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Notification_Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "notification");

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "notification",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    recipient_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    protected_payload = table.Column<byte[]>(type: "bytea", nullable: true),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status_changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    lease_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_messages", x => x.id);
                    table.CheckConstraint("ck_outbox_messages_attempts", "attempts >= 0");
                    table.CheckConstraint("ck_outbox_messages_expiry", "expires_at > created_at");
                    table.CheckConstraint("ck_outbox_messages_kind", "kind IN ('PasswordReset', 'Invitation')");
                    table.CheckConstraint("ck_outbox_messages_lease", "(status = 'Claimed') = (lease_until IS NOT NULL)");
                    table.CheckConstraint("ck_outbox_messages_next_attempt_at", "next_attempt_at >= created_at");
                    table.CheckConstraint("ck_outbox_messages_payload_by_status", "(status IN ('Pending', 'Claimed') AND protected_payload IS NOT NULL) OR (status IN ('Sent', 'Cancelled', 'Expired') AND protected_payload IS NULL) OR status = 'DeadLettered'");
                    table.CheckConstraint("ck_outbox_messages_payload_length", "protected_payload IS NULL OR octet_length(protected_payload) BETWEEN 1 AND 512");
                    table.CheckConstraint("ck_outbox_messages_status", "status IN ('Pending', 'Claimed', 'Sent', 'DeadLettered', 'Cancelled', 'Expired')");
                    table.CheckConstraint("ck_outbox_messages_status_changed_at", "status_changed_at >= created_at");
                    table.ForeignKey(
                        name: "fk_outbox_messages_users_recipient_user_id",
                        column: x => x.recipient_user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_due",
                schema: "notification",
                table: "outbox_messages",
                columns: new[] { "next_attempt_at", "id" },
                filter: "status = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_recipient_user_id",
                schema: "notification",
                table: "outbox_messages",
                column: "recipient_user_id");

            migrationBuilder.CreateIndex(
                name: "ux_outbox_messages_pending_per_recipient_kind",
                schema: "notification",
                table: "outbox_messages",
                columns: new[] { "recipient_user_id", "kind" },
                unique: true,
                filter: "status = 'Pending'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Destroys every queued notification. Harmless only while no flow enqueues (until slice S5); afterwards a
            // production rollback must not use this Down (backend-architecture.md §8.1).
            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "notification");

            migrationBuilder.Sql("DROP SCHEMA notification RESTRICT;");
        }
    }
}
