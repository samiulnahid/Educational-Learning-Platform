using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Content_LessonStructure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "kind",
                schema: "content",
                table: "versions",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "sort_order",
                schema: "content",
                table: "items",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddCheckConstraint(
                name: "ck_versions_kind",
                schema: "content",
                table: "versions",
                sql: "kind IS NULL OR kind IN ('Note', 'Overview', 'LearningObjectives', 'Explanation', 'Definition', 'Formula', 'FormulaSheet', 'Example', 'Application', 'CommonMistakes', 'StepByStep')");

            // L2.1: the kind and order rules in the content triggers, the backfills (existing lessons are Notes; Active
            // items numbered per anchor by creation) and the end of the temporary sort_order default.
            migrationBuilder.Sql(ContentLessonStructureSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Refused while authored lesson kinds or a custom lesson order exist; then the trigger functions as they were before L2.1.
            migrationBuilder.Sql(ContentLessonStructureSql.DownGuard);
            migrationBuilder.Sql(ContentLessonStructureSql.Down);

            migrationBuilder.DropCheckConstraint(
                name: "ck_versions_kind",
                schema: "content",
                table: "versions");

            migrationBuilder.DropColumn(
                name: "kind",
                schema: "content",
                table: "versions");

            migrationBuilder.DropColumn(
                name: "sort_order",
                schema: "content",
                table: "items");
        }
    }
}
