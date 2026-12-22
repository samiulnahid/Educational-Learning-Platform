using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Assessment_Revision : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "revision_attempts",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    student_id = table.Column<Guid>(type: "uuid", nullable: false),
                    class_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    question_count = table.Column<int>(type: "integer", nullable: false),
                    correct_count = table.Column<int>(type: "integer", nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_revision_attempts", x => x.id);
                    table.CheckConstraint("ck_revision_attempts_question_count", "question_count BETWEEN 1 AND 50");
                    table.CheckConstraint("ck_revision_attempts_status", "status IN ('InProgress', 'Submitted')");
                    table.CheckConstraint("ck_revision_attempts_status_fields", "(status = 'InProgress' AND correct_count IS NULL AND submitted_at IS NULL) OR (status = 'Submitted' AND correct_count BETWEEN 0 AND question_count AND submitted_at IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_revision_attempts_classes_class_id",
                        column: x => x.class_id,
                        principalSchema: "academic",
                        principalTable: "classes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_revision_attempts_users_student_id",
                        column: x => x.student_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "revision_attempt_questions",
                schema: "assessment",
                columns: table => new
                {
                    attempt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    option_order = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    selected_option_ids = table.Column<Guid[]>(type: "uuid[]", nullable: true),
                    is_correct = table.Column<bool>(type: "boolean", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_revision_attempt_questions", x => new { x.attempt_id, x.position });
                    table.CheckConstraint("ck_revision_attempt_questions_answer", "(selected_option_ids IS NULL AND is_correct IS NULL) OR (selected_option_ids IS NOT NULL AND is_correct IS NOT NULL AND selected_option_ids <@ option_order AND cardinality(selected_option_ids) <= 8)");
                    table.CheckConstraint("ck_revision_attempt_questions_option_order", "cardinality(option_order) >= 2 AND cardinality(option_order) <= 8 AND array_position(option_order, NULL::uuid) IS NULL");
                    table.CheckConstraint("ck_revision_attempt_questions_position", "position BETWEEN 1 AND 50");
                    table.ForeignKey(
                        name: "fk_revision_attempt_questions_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "content",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_revision_attempt_questions_revision_attempts_attempt_id",
                        column: x => x.attempt_id,
                        principalSchema: "assessment",
                        principalTable: "revision_attempts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_revision_attempt_questions_versions_version_id",
                        column: x => x.version_id,
                        principalSchema: "content",
                        principalTable: "versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_revision_attempt_questions_item_id",
                schema: "assessment",
                table: "revision_attempt_questions",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "ix_revision_attempt_questions_version_id",
                schema: "assessment",
                table: "revision_attempt_questions",
                column: "version_id");

            migrationBuilder.CreateIndex(
                name: "ux_revision_attempt_questions_attempt_id_item_id",
                schema: "assessment",
                table: "revision_attempt_questions",
                columns: new[] { "attempt_id", "item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_revision_attempts_class_id",
                schema: "assessment",
                table: "revision_attempts",
                column: "class_id");

            migrationBuilder.CreateIndex(
                name: "ix_revision_attempts_student_id_class_id_submitted_at",
                schema: "assessment",
                table: "revision_attempts",
                columns: new[] { "student_id", "class_id", "submitted_at" });

            migrationBuilder.CreateIndex(
                name: "ux_revision_attempts_student_id_class_id_in_progress",
                schema: "assessment",
                table: "revision_attempts",
                columns: new[] { "student_id", "class_id" },
                unique: true,
                filter: "status = 'InProgress'");

            migrationBuilder.Sql(AssessmentRevisionSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AssessmentRevisionSql.DownGuard);
            migrationBuilder.Sql(AssessmentRevisionSql.Down);

            migrationBuilder.DropTable(
                name: "revision_attempt_questions",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "revision_attempts",
                schema: "assessment");
        }
    }
}
