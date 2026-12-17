using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Assessment_CqGrading : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_test_attempt_answers_option_order",
                schema: "assessment",
                table: "test_attempt_answers");

            migrationBuilder.AddUniqueConstraint(
                name: "ux_test_attempt_answers_attempt_id_position_version_id",
                schema: "assessment",
                table: "test_attempt_answers",
                columns: new[] { "attempt_id", "position", "version_id" });

            migrationBuilder.CreateTable(
                name: "test_attempt_cq_parts",
                schema: "assessment",
                columns: table => new
                {
                    attempt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    part_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    part_position = table.Column<int>(type: "integer", nullable: false),
                    max_marks = table.Column<int>(type: "integer", nullable: false),
                    answer_text = table.Column<string>(type: "text", nullable: true),
                    answered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    marks = table.Column<int>(type: "integer", nullable: true),
                    comment = table.Column<string>(type: "text", nullable: true),
                    graded_by = table.Column<Guid>(type: "uuid", nullable: true),
                    graded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_test_attempt_cq_parts", x => new { x.attempt_id, x.part_id });
                    table.CheckConstraint("ck_test_attempt_cq_parts_answer", "answer_text IS NULL OR (answer_text ~ '[^[:space:]]' AND char_length(answer_text) <= 5000)");
                    table.CheckConstraint("ck_test_attempt_cq_parts_answered_at", "(answer_text IS NULL) = (answered_at IS NULL)");
                    table.CheckConstraint("ck_test_attempt_cq_parts_comment", "comment IS NULL OR (comment ~ '[^[:space:]]' AND char_length(comment) <= 2000)");
                    table.CheckConstraint("ck_test_attempt_cq_parts_grade", "(marks IS NULL AND comment IS NULL AND graded_by IS NULL AND graded_at IS NULL) OR (marks IS NOT NULL AND graded_by IS NOT NULL AND graded_at IS NOT NULL)");
                    table.CheckConstraint("ck_test_attempt_cq_parts_marks", "marks IS NULL OR (marks >= 0 AND marks <= max_marks)");
                    table.CheckConstraint("ck_test_attempt_cq_parts_max_marks", "max_marks >= 1 AND max_marks <= 20");
                    table.CheckConstraint("ck_test_attempt_cq_parts_part_position", "part_position >= 1 AND part_position <= 10");
                    table.ForeignKey(
                        name: "fk_test_attempt_cq_parts_answers",
                        columns: x => new { x.attempt_id, x.position, x.version_id },
                        principalSchema: "assessment",
                        principalTable: "test_attempt_answers",
                        principalColumns: new[] { "attempt_id", "position", "version_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_test_attempt_cq_parts_cq_parts",
                        columns: x => new { x.part_id, x.version_id },
                        principalSchema: "content",
                        principalTable: "cq_parts",
                        principalColumns: new[] { "id", "version_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_test_attempt_cq_parts_users_graded_by",
                        column: x => x.graded_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "test_attempt_graders",
                schema: "assessment",
                columns: table => new
                {
                    attempt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    grader_id = table.Column<Guid>(type: "uuid", nullable: true),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_test_attempt_graders", x => x.attempt_id);
                    table.ForeignKey(
                        name: "fk_test_attempt_graders_test_attempts_attempt_id",
                        column: x => x.attempt_id,
                        principalSchema: "assessment",
                        principalTable: "test_attempts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_test_attempt_graders_users_grader_id",
                        column: x => x.grader_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "test_result_releases",
                schema: "assessment",
                columns: table => new
                {
                    test_id = table.Column<Guid>(type: "uuid", nullable: false),
                    released_by = table.Column<Guid>(type: "uuid", nullable: false),
                    released_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_test_result_releases", x => x.test_id);
                    table.ForeignKey(
                        name: "fk_test_result_releases_tests_test_id",
                        column: x => x.test_id,
                        principalSchema: "assessment",
                        principalTable: "tests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_test_result_releases_users_released_by",
                        column: x => x.released_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_test_attempt_answers_cq_ungraded",
                schema: "assessment",
                table: "test_attempt_answers",
                sql: "cardinality(option_order) > 0 OR is_correct IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_test_attempt_answers_option_order",
                schema: "assessment",
                table: "test_attempt_answers",
                sql: "(cardinality(option_order) = 0 OR (cardinality(option_order) >= 2 AND cardinality(option_order) <= 8)) AND array_position(option_order, NULL::uuid) IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_test_attempt_cq_parts_attempt_id_position_version_id",
                schema: "assessment",
                table: "test_attempt_cq_parts",
                columns: new[] { "attempt_id", "position", "version_id" });

            migrationBuilder.CreateIndex(
                name: "ix_test_attempt_cq_parts_graded_by",
                schema: "assessment",
                table: "test_attempt_cq_parts",
                column: "graded_by");

            migrationBuilder.CreateIndex(
                name: "ix_test_attempt_cq_parts_part_id_version_id",
                schema: "assessment",
                table: "test_attempt_cq_parts",
                columns: new[] { "part_id", "version_id" });

            migrationBuilder.CreateIndex(
                name: "ix_test_attempt_graders_grader_id",
                schema: "assessment",
                table: "test_attempt_graders",
                column: "grader_id");

            migrationBuilder.CreateIndex(
                name: "ix_test_result_releases_released_by",
                schema: "assessment",
                table: "test_result_releases",
                column: "released_by");

            migrationBuilder.Sql(AssessmentCqGradingSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AssessmentCqGradingSql.DownGuard);
            migrationBuilder.Sql(AssessmentCqGradingSql.Down);

            migrationBuilder.DropTable(
                name: "test_attempt_cq_parts",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "test_attempt_graders",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "test_result_releases",
                schema: "assessment");

            migrationBuilder.DropUniqueConstraint(
                name: "ux_test_attempt_answers_attempt_id_position_version_id",
                schema: "assessment",
                table: "test_attempt_answers");

            migrationBuilder.DropCheckConstraint(
                name: "ck_test_attempt_answers_cq_ungraded",
                schema: "assessment",
                table: "test_attempt_answers");

            migrationBuilder.DropCheckConstraint(
                name: "ck_test_attempt_answers_option_order",
                schema: "assessment",
                table: "test_attempt_answers");

            migrationBuilder.AddCheckConstraint(
                name: "ck_test_attempt_answers_option_order",
                schema: "assessment",
                table: "test_attempt_answers",
                sql: "cardinality(option_order) >= 2 AND cardinality(option_order) <= 8 AND array_position(option_order, NULL::uuid) IS NULL");
        }
    }
}
