using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// S2.1a (SZ-03): the permission catalog and the role mappings. Additive; touches no existing table or row.
    /// <list type="bullet">
    /// <item><c>identity.permissions</c>: the eight catalog entries with fixed ids (R7) and their delegability
    /// (R1: <c>audit.read</c> is not delegable yet); unique key (<c>id</c>, <c>is_delegable</c>).</item>
    /// <item><c>identity.role_permissions</c>: empty (decision 4). The check constraint accepts only AcademicAdmin and
    /// Marketing (R6); <c>is_delegable</c> is generated and always true, so the composite foreign key accepts only
    /// delegable permissions (N1). Both rules hold for direct SQL too.</item>
    /// </list>
    /// Down drops exactly these two tables. Authorization does not use them yet (S2.1b).
    /// </summary>
    public partial class Identity_RolePermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "permissions",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    group = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    is_delegable = table.Column<bool>(type: "boolean", nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_permissions", x => x.id);
                    table.UniqueConstraint("ux_permissions_id_is_delegable", x => new { x.id, x.is_delegable });
                });

            migrationBuilder.CreateTable(
                name: "role_permissions",
                schema: "identity",
                columns: table => new
                {
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    permission_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_delegable = table.Column<bool>(type: "boolean", nullable: false, computedColumnSql: "true", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_role_permissions", x => new { x.role_id, x.permission_id });
                    table.CheckConstraint("ck_role_permissions_role_id", "role_id IN ('00000000-0000-7000-8000-000000000002', '00000000-0000-7000-8000-000000000003')");
                    table.ForeignKey(
                        name: "fk_role_permissions_permissions_delegable",
                        columns: x => new { x.permission_id, x.is_delegable },
                        principalSchema: "identity",
                        principalTable: "permissions",
                        principalColumns: new[] { "id", "is_delegable" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_role_permissions_roles_role_id",
                        column: x => x.role_id,
                        principalSchema: "identity",
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "identity",
                table: "permissions",
                columns: new[] { "id", "code", "description", "group", "is_delegable" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-7000-8000-000000000101"), "users.read", "List and view user accounts.", "users", true },
                    { new Guid("00000000-0000-7000-8000-000000000102"), "users.invite", "Invite user accounts.", "users", false },
                    { new Guid("00000000-0000-7000-8000-000000000103"), "users.manage-status", "Change the status of user accounts.", "users", true },
                    { new Guid("00000000-0000-7000-8000-000000000104"), "roles.manage", "Manage role permissions.", "roles", false },
                    { new Guid("00000000-0000-7000-8000-000000000105"), "sessions.manage", "Revoke other users' sessions.", "sessions", false },
                    { new Guid("00000000-0000-7000-8000-000000000106"), "audit.read", "Read the audit log.", "audit", false },
                    { new Guid("00000000-0000-7000-8000-000000000107"), "marketing.manage", "Manage marketing profiles.", "marketing", true },
                    { new Guid("00000000-0000-7000-8000-000000000108"), "settings.manage", "Manage platform settings.", "settings", false }
                });

            migrationBuilder.CreateIndex(
                name: "ux_permissions_code",
                schema: "identity",
                table: "permissions",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_role_permissions_permission_id_is_delegable",
                schema: "identity",
                table: "role_permissions",
                columns: new[] { "permission_id", "is_delegable" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "role_permissions",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "permissions",
                schema: "identity");
        }
    }
}
