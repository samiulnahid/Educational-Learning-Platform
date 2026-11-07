using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// S1.3c (approved decision D-1): <c>identity.sessions.security_stamp_hash</c>, the SHA-256 of the
    /// user's security stamp at sign-in. Additive; hand-edited so that existing rows are handled safely:
    /// <list type="number">
    /// <item>add the column as nullable;</item>
    /// <item>revoke every session that is still active (reason <c>security_stamp_migration</c>) and fill
    /// in the hash of its user's current stamp: such sessions predate stamp tracking and must not be used.
    /// Sessions already revoked keep their own time and reason;</item>
    /// <item>make the column NOT NULL;</item>
    /// <item>add the 32-byte length check.</item>
    /// </list>
    /// Down removes only the check constraint and the column. It does not restore sessions revoked by Up.
    /// </summary>
    public partial class Identity_SessionSecurityStamp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "security_stamp_hash",
                schema: "identity",
                table: "sessions",
                type: "bytea",
                nullable: true);

            // SET expressions read the row's old values, so the CASE sees the original revoked_at.
            migrationBuilder.Sql(
                """
                UPDATE identity.sessions AS s
                SET security_stamp_hash = sha256(convert_to(COALESCE(u.security_stamp, ''), 'UTF8')),
                    revoked_reason = CASE WHEN s.revoked_at IS NULL THEN 'security_stamp_migration' ELSE s.revoked_reason END,
                    revoked_at = COALESCE(s.revoked_at, now())
                FROM identity.users AS u
                WHERE u.id = s.user_id;
                """);

            migrationBuilder.AlterColumn<byte[]>(
                name: "security_stamp_hash",
                schema: "identity",
                table: "sessions",
                type: "bytea",
                nullable: false,
                oldClrType: typeof(byte[]),
                oldType: "bytea",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_sessions_security_stamp_hash_length",
                schema: "identity",
                table: "sessions",
                sql: "octet_length(security_stamp_hash) = 32");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_sessions_security_stamp_hash_length",
                schema: "identity",
                table: "sessions");

            migrationBuilder.DropColumn(
                name: "security_stamp_hash",
                schema: "identity",
                table: "sessions");
        }
    }
}
