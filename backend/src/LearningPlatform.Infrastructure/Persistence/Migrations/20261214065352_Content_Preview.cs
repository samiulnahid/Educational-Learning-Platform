using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Content_Preview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_preview",
                schema: "content",
                table: "items",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // The item update trigger must allow the new column to change (and only it, besides the existing ones).
            migrationBuilder.Sql(ContentPreviewSql.Up);

            migrationBuilder.InsertData(
                schema: "identity",
                table: "permissions",
                columns: new[] { "id", "code", "description", "group", "is_delegable" },
                values: new object[] { new Guid("00000000-0000-7000-8000-000000000115"), "content.preview", "Designate content items as free previews for Students.", "content", true });

            migrationBuilder.InsertData(
                schema: "identity",
                table: "permission_role_eligibility",
                columns: new[] { "permission_id", "role_id" },
                values: new object[] { new Guid("00000000-0000-7000-8000-000000000115"), new Guid("00000000-0000-7000-8000-000000000002") });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permission_role_eligibility",
                keyColumns: new[] { "permission_id", "role_id" },
                keyValues: new object[] { new Guid("00000000-0000-7000-8000-000000000115"), new Guid("00000000-0000-7000-8000-000000000002") });

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-000000000115"));

            // Restore the original item update trigger before the column goes.
            migrationBuilder.Sql(ContentPreviewSql.Down);

            migrationBuilder.DropColumn(
                name: "is_preview",
                schema: "content",
                table: "items");
        }
    }
}
