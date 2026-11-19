using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// OB-59 (2026-11-19): the per-role permission delegation policy. Creates <c>identity.permission_role_eligibility</c>
    /// seeded from the code catalog and adds the composite foreign key that lets <c>role_permissions</c> store only
    /// grants the policy allows. Approved behaviour for existing forbidden grants: the migration <b>fails and stops</b>
    /// with a message naming them (nothing is removed silently); an administrator removes them through the audited
    /// Roles API first and applies the migration again.
    /// </summary>
    public partial class Identity_PermissionRoleEligibility : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "permission_role_eligibility",
                schema: "identity",
                columns: table => new
                {
                    permission_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_permission_role_eligibility", x => new { x.permission_id, x.role_id });
                    table.CheckConstraint("ck_permission_role_eligibility_role_id", "role_id IN ('00000000-0000-7000-8000-000000000002', '00000000-0000-7000-8000-000000000003')");
                    table.ForeignKey(
                        name: "fk_permission_role_eligibility_permissions_permission_id",
                        column: x => x.permission_id,
                        principalSchema: "identity",
                        principalTable: "permissions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_permission_role_eligibility_roles_role_id",
                        column: x => x.role_id,
                        principalSchema: "identity",
                        principalTable: "roles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "identity",
                table: "permission_role_eligibility",
                columns: new[] { "permission_id", "role_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-7000-8000-000000000101"), new Guid("00000000-0000-7000-8000-000000000002") },
                    { new Guid("00000000-0000-7000-8000-000000000103"), new Guid("00000000-0000-7000-8000-000000000002") },
                    { new Guid("00000000-0000-7000-8000-000000000107"), new Guid("00000000-0000-7000-8000-000000000003") },
                    { new Guid("00000000-0000-7000-8000-000000000109"), new Guid("00000000-0000-7000-8000-000000000002") },
                    { new Guid("00000000-0000-7000-8000-000000000110"), new Guid("00000000-0000-7000-8000-000000000002") }
                });

            migrationBuilder.CreateIndex(
                name: "ix_role_permissions_permission_id_role_id",
                schema: "identity",
                table: "role_permissions",
                columns: new[] { "permission_id", "role_id" });

            migrationBuilder.CreateIndex(
                name: "ix_permission_role_eligibility_role_id",
                schema: "identity",
                table: "permission_role_eligibility",
                column: "role_id");

            // Fail and stop (OB-59) when stored grants contradict the policy, naming them; the foreign key below would
            // also fail, but only with a generic constraint error.
            migrationBuilder.Sql("""
                DO $$
                DECLARE offending text;
                BEGIN
                    SELECT string_agg(r.name || ' -> ' || p.code, ', ' ORDER BY r.name, p.code)
                    INTO offending
                    FROM identity.role_permissions rp
                    JOIN identity.roles r ON r.id = rp.role_id
                    JOIN identity.permissions p ON p.id = rp.permission_id
                    WHERE NOT EXISTS (
                        SELECT 1 FROM identity.permission_role_eligibility e
                        WHERE e.permission_id = rp.permission_id AND e.role_id = rp.role_id);
                    IF offending IS NOT NULL THEN
                        RAISE EXCEPTION 'OB-59: stored role permission grants are not allowed by the per-role delegation policy: %. Remove them through PUT /api/v1/roles/{id}/permissions (audited) and apply the migration again.', offending;
                    END IF;
                END $$;
                """);

            migrationBuilder.AddForeignKey(
                name: "fk_role_permissions_permission_role_eligibility",
                schema: "identity",
                table: "role_permissions",
                columns: new[] { "permission_id", "role_id" },
                principalSchema: "identity",
                principalTable: "permission_role_eligibility",
                principalColumns: new[] { "permission_id", "role_id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_role_permissions_permission_role_eligibility",
                schema: "identity",
                table: "role_permissions");

            migrationBuilder.DropTable(
                name: "permission_role_eligibility",
                schema: "identity");

            migrationBuilder.DropIndex(
                name: "ix_role_permissions_permission_id_role_id",
                schema: "identity",
                table: "role_permissions");
        }
    }
}
