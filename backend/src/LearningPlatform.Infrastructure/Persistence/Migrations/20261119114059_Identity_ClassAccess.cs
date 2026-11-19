using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// M4b (S4.1b, 2026-11-19; S4-D2, S4-D4, S4-D7, S4-D15, OB-1, OB-2, OB-4): class access persistence. Adds the
    /// alternate key <c>users (id, role_id)</c>; <c>identity.user_class_access</c> (AcademicAdmin and Marketing only);
    /// <c>identity.student_class_access</c> (Students only, status Approved/Revoked); the optional primary class of
    /// <c>student_profiles</c> with a deferred composite foreign key to an approved access row of the same Student; and
    /// the SuperAdmin-only permission <c>users.manage-class-access</c> (no eligibility row, OB-59). Additive: both tables
    /// start empty (default deny, S4-D4), every existing profile gets no primary class, nothing is backfilled. Down removes
    /// exactly these objects and only the permission it added. Follows M4a (<c>Identity_StudentDeclaredClass</c>).
    /// </summary>
    public partial class Identity_ClassAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "primary_class_id",
                schema: "identity",
                table: "student_profiles",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "primary_class_access_status",
                schema: "identity",
                table: "student_profiles",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true,
                computedColumnSql: "'Approved'",
                stored: true);

            migrationBuilder.AddUniqueConstraint(
                name: "ux_users_id_role_id",
                schema: "identity",
                table: "users",
                columns: new[] { "id", "role_id" });

            migrationBuilder.CreateTable(
                name: "student_class_access",
                schema: "identity",
                columns: table => new
                {
                    student_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    class_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: false),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_by = table.Column<Guid>(type: "uuid", nullable: true),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false, computedColumnSql: "'00000000-0000-7000-8000-000000000004'::uuid", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_student_class_access", x => new { x.student_user_id, x.class_id });
                    table.CheckConstraint("ck_student_class_access_revocation", "(status = 'Approved' AND revoked_by IS NULL AND revoked_at IS NULL) OR (status = 'Revoked' AND revoked_by IS NOT NULL AND revoked_at IS NOT NULL AND revoked_at >= approved_at)");
                    table.CheckConstraint("ck_student_class_access_status", "status IN ('Approved', 'Revoked')");
                    table.ForeignKey(
                        name: "fk_student_class_access_classes_class_id",
                        column: x => x.class_id,
                        principalSchema: "academic",
                        principalTable: "classes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_student_class_access_users_approved_by",
                        column: x => x.approved_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_student_class_access_users_revoked_by",
                        column: x => x.revoked_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_student_class_access_users_student_user_id_role_id",
                        columns: x => new { x.student_user_id, x.role_id },
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumns: new[] { "id", "role_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "user_class_access",
                schema: "identity",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    class_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role_id = table.Column<Guid>(type: "uuid", nullable: false),
                    granted_by = table.Column<Guid>(type: "uuid", nullable: false),
                    granted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_class_access", x => new { x.user_id, x.class_id });
                    table.CheckConstraint("ck_user_class_access_role_id", "role_id IN ('00000000-0000-7000-8000-000000000002', '00000000-0000-7000-8000-000000000003')");
                    table.ForeignKey(
                        name: "fk_user_class_access_classes_class_id",
                        column: x => x.class_id,
                        principalSchema: "academic",
                        principalTable: "classes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_user_class_access_users_granted_by",
                        column: x => x.granted_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_user_class_access_users_user_id_role_id",
                        columns: x => new { x.user_id, x.role_id },
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumns: new[] { "id", "role_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "identity",
                table: "permissions",
                columns: new[] { "id", "code", "description", "group", "is_delegable" },
                values: new object[] { new Guid("00000000-0000-7000-8000-000000000111"), "users.manage-class-access", "Grant and revoke class access.", "users", false });

            migrationBuilder.CreateIndex(
                name: "ix_student_class_access_approved_by",
                schema: "identity",
                table: "student_class_access",
                column: "approved_by");

            migrationBuilder.CreateIndex(
                name: "ix_student_class_access_class_id",
                schema: "identity",
                table: "student_class_access",
                column: "class_id");

            migrationBuilder.CreateIndex(
                name: "ix_student_class_access_revoked_by",
                schema: "identity",
                table: "student_class_access",
                column: "revoked_by");

            migrationBuilder.CreateIndex(
                name: "ix_student_class_access_student_user_id_role_id",
                schema: "identity",
                table: "student_class_access",
                columns: new[] { "student_user_id", "role_id" });

            migrationBuilder.CreateIndex(
                name: "ux_student_class_access_student_user_id_class_id_status",
                schema: "identity",
                table: "student_class_access",
                columns: new[] { "student_user_id", "class_id", "status" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_user_class_access_class_id",
                schema: "identity",
                table: "user_class_access",
                column: "class_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_class_access_granted_by",
                schema: "identity",
                table: "user_class_access",
                column: "granted_by");

            migrationBuilder.CreateIndex(
                name: "ix_user_class_access_user_id_role_id",
                schema: "identity",
                table: "user_class_access",
                columns: new[] { "user_id", "role_id" });

            // OB-4: the primary class is always an APPROVED class of THIS Student. Not in the EF model: EF cannot express
            // DEFERRABLE, and modelling it would make student_class_access.status part of a key. Deferred to commit, so a
            // revocation and the clearing of that primary class can be saved together in any order; a revocation alone
            // fails at commit. MATCH SIMPLE: a NULL primary class is not checked.
            migrationBuilder.Sql("""
                ALTER TABLE identity.student_profiles
                    ADD CONSTRAINT fk_student_profiles_student_class_access_primary_class
                    FOREIGN KEY (user_id, primary_class_id, primary_class_access_status)
                    REFERENCES identity.student_class_access (student_user_id, class_id, status)
                    ON UPDATE NO ACTION ON DELETE NO ACTION
                    DEFERRABLE INITIALLY DEFERRED;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "ALTER TABLE identity.student_profiles DROP CONSTRAINT fk_student_profiles_student_class_access_primary_class;");

            migrationBuilder.DropTable(
                name: "student_class_access",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "user_class_access",
                schema: "identity");

            migrationBuilder.DropUniqueConstraint(
                name: "ux_users_id_role_id",
                schema: "identity",
                table: "users");

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-000000000111"));

            migrationBuilder.DropColumn(
                name: "primary_class_access_status",
                schema: "identity",
                table: "student_profiles");

            migrationBuilder.DropColumn(
                name: "primary_class_id",
                schema: "identity",
                table: "student_profiles");
        }
    }
}
