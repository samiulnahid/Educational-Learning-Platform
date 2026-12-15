using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Content_CqQuestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_items_content_type",
                schema: "content",
                table: "items");

            migrationBuilder.CreateTable(
                name: "cq_parts",
                schema: "content",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    marks = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cq_parts", x => x.id);
                    table.UniqueConstraint("ux_cq_parts_id_version_id", x => new { x.id, x.version_id });
                    table.CheckConstraint("ck_cq_parts_marks", "marks BETWEEN 1 AND 20");
                    table.CheckConstraint("ck_cq_parts_position", "position BETWEEN 1 AND 10");
                    table.ForeignKey(
                        name: "fk_cq_parts_versions_version_id",
                        column: x => x.version_id,
                        principalSchema: "content",
                        principalTable: "versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cq_part_answers",
                schema: "content",
                columns: table => new
                {
                    part_id = table.Column<Guid>(type: "uuid", nullable: false),
                    language_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    model_answer = table.Column<string>(type: "text", nullable: true),
                    marking_guide = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cq_part_answers", x => new { x.part_id, x.language_code });
                    table.CheckConstraint("ck_cq_part_answers_marking_guide", "marking_guide IS NULL OR (marking_guide ~ '[^[:space:]]' AND char_length(marking_guide) <= 5000)");
                    table.CheckConstraint("ck_cq_part_answers_model_answer", "model_answer IS NULL OR (model_answer ~ '[^[:space:]]' AND char_length(model_answer) <= 10000)");
                    table.CheckConstraint("ck_cq_part_answers_present", "model_answer IS NOT NULL OR marking_guide IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_cq_part_answers_languages_language_code",
                        column: x => x.language_code,
                        principalSchema: "platform",
                        principalTable: "languages",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cq_part_answers_parts",
                        columns: x => new { x.part_id, x.version_id },
                        principalSchema: "content",
                        principalTable: "cq_parts",
                        principalColumns: new[] { "id", "version_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cq_part_prompts",
                schema: "content",
                columns: table => new
                {
                    part_id = table.Column<Guid>(type: "uuid", nullable: false),
                    language_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cq_part_prompts", x => new { x.part_id, x.language_code });
                    table.CheckConstraint("ck_cq_part_prompts_text", "text ~ '[^[:space:]]' AND char_length(text) <= 2000");
                    table.ForeignKey(
                        name: "fk_cq_part_prompts_languages_language_code",
                        column: x => x.language_code,
                        principalSchema: "platform",
                        principalTable: "languages",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cq_part_prompts_parts",
                        columns: x => new { x.part_id, x.version_id },
                        principalSchema: "content",
                        principalTable: "cq_parts",
                        principalColumns: new[] { "id", "version_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_items_content_type",
                schema: "content",
                table: "items",
                sql: "content_type IN ('TextNote', 'McqQuestion', 'CqQuestion')");

            migrationBuilder.CreateIndex(
                name: "ix_cq_part_answers_language_code",
                schema: "content",
                table: "cq_part_answers",
                column: "language_code");

            migrationBuilder.CreateIndex(
                name: "ix_cq_part_answers_part_id_version_id",
                schema: "content",
                table: "cq_part_answers",
                columns: new[] { "part_id", "version_id" });

            migrationBuilder.CreateIndex(
                name: "ix_cq_part_answers_version_id",
                schema: "content",
                table: "cq_part_answers",
                column: "version_id");

            migrationBuilder.CreateIndex(
                name: "ix_cq_part_prompts_language_code",
                schema: "content",
                table: "cq_part_prompts",
                column: "language_code");

            migrationBuilder.CreateIndex(
                name: "ix_cq_part_prompts_part_id_version_id",
                schema: "content",
                table: "cq_part_prompts",
                columns: new[] { "part_id", "version_id" });

            migrationBuilder.CreateIndex(
                name: "ix_cq_part_prompts_version_id",
                schema: "content",
                table: "cq_part_prompts",
                column: "version_id");

            migrationBuilder.CreateIndex(
                name: "ux_cq_parts_version_id_position",
                schema: "content",
                table: "cq_parts",
                columns: new[] { "version_id", "position" },
                unique: true);

            migrationBuilder.Sql(ContentCqQuestionsSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ContentCqQuestionsSql.DownGuard);
            migrationBuilder.Sql(ContentCqQuestionsSql.Down);

            migrationBuilder.DropTable(
                name: "cq_part_answers",
                schema: "content");

            migrationBuilder.DropTable(
                name: "cq_part_prompts",
                schema: "content");

            migrationBuilder.DropTable(
                name: "cq_parts",
                schema: "content");

            migrationBuilder.DropCheckConstraint(
                name: "ck_items_content_type",
                schema: "content",
                table: "items");

            migrationBuilder.AddCheckConstraint(
                name: "ck_items_content_type",
                schema: "content",
                table: "items",
                sql: "content_type IN ('TextNote', 'McqQuestion')");
        }
    }
}
