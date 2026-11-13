using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Identity_TwoFactor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "two_factor_last_time_step",
                schema: "identity",
                table: "users",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "recovery_codes",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    consumed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_recovery_codes", x => x.id);
                    table.CheckConstraint("ck_recovery_codes_code_hash_length", "octet_length(code_hash) = 32");
                    table.ForeignKey(
                        name: "fk_recovery_codes_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "two_factor_challenges",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purpose = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    token_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    security_stamp_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    pending_secret = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    consumed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_two_factor_challenges", x => x.id);
                    table.CheckConstraint("ck_two_factor_challenges_lifetime", "expires_at > created_at AND expires_at <= created_at + interval '300 seconds'");
                    table.CheckConstraint("ck_two_factor_challenges_pending_secret", "pending_secret IS NULL OR purpose = 'Setup'");
                    table.CheckConstraint("ck_two_factor_challenges_purpose", "purpose IN ('Verify', 'Setup')");
                    table.CheckConstraint("ck_two_factor_challenges_security_stamp_hash_length", "octet_length(security_stamp_hash) = 32");
                    table.CheckConstraint("ck_two_factor_challenges_token_hash_length", "octet_length(token_hash) = 32");
                    table.ForeignKey(
                        name: "fk_two_factor_challenges_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_recovery_codes_user_id",
                schema: "identity",
                table: "recovery_codes",
                column: "user_id",
                filter: "consumed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_recovery_codes_code_hash",
                schema: "identity",
                table: "recovery_codes",
                column: "code_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_two_factor_challenges_user_id",
                schema: "identity",
                table: "two_factor_challenges",
                column: "user_id",
                filter: "consumed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_two_factor_challenges_token_hash",
                schema: "identity",
                table: "two_factor_challenges",
                column: "token_hash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "recovery_codes",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "two_factor_challenges",
                schema: "identity");

            migrationBuilder.DropColumn(
                name: "two_factor_last_time_step",
                schema: "identity",
                table: "users");
        }
    }
}
