using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// S4.1 (S4-D15, 2026-11-19): the Student's <b>declared</b> class. Adds the nullable
    /// <c>identity.student_profiles.declared_class_id</c> with a <c>RESTRICT</c> foreign key to the canonical
    /// <c>academic.classes</c>. Additive only: existing profiles keep <c>NULL</c>, nothing is backfilled (S4-D4). The
    /// column is descriptive and never an access source; approved class access is a separate table (OB-1).
    /// </summary>
    public partial class Identity_StudentDeclaredClass : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "declared_class_id",
                schema: "identity",
                table: "student_profiles",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_student_profiles_declared_class_id",
                schema: "identity",
                table: "student_profiles",
                column: "declared_class_id");

            migrationBuilder.AddForeignKey(
                name: "fk_student_profiles_classes_declared_class_id",
                schema: "identity",
                table: "student_profiles",
                column: "declared_class_id",
                principalSchema: "academic",
                principalTable: "classes",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_student_profiles_classes_declared_class_id",
                schema: "identity",
                table: "student_profiles");

            migrationBuilder.DropIndex(
                name: "ix_student_profiles_declared_class_id",
                schema: "identity",
                table: "student_profiles");

            migrationBuilder.DropColumn(
                name: "declared_class_id",
                schema: "identity",
                table: "student_profiles");
        }
    }
}
