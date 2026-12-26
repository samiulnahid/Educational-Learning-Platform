using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StudentTools_BookmarksNotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "student_tools");

            migrationBuilder.CreateTable(
                name: "bookmarks",
                schema: "student_tools",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    student_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    content_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quiz_id = table.Column<Guid>(type: "uuid", nullable: true),
                    test_id = table.Column<Guid>(type: "uuid", nullable: true),
                    class_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bookmarks", x => x.id);
                    table.CheckConstraint("ck_bookmarks_target", "(target_kind = 'Lesson' AND content_item_id IS NOT NULL AND quiz_id IS NULL AND test_id IS NULL) OR (target_kind = 'Quiz' AND quiz_id IS NOT NULL AND content_item_id IS NULL AND test_id IS NULL) OR (target_kind = 'Test' AND test_id IS NOT NULL AND content_item_id IS NULL AND quiz_id IS NULL)");
                    table.CheckConstraint("ck_bookmarks_target_kind", "target_kind IN ('Lesson', 'Quiz', 'Test')");
                    table.ForeignKey(
                        name: "fk_bookmarks_classes_class_id",
                        column: x => x.class_id,
                        principalSchema: "academic",
                        principalTable: "classes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_bookmarks_items_content_item_id",
                        column: x => x.content_item_id,
                        principalSchema: "content",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_bookmarks_quizzes_quiz_id",
                        column: x => x.quiz_id,
                        principalSchema: "assessment",
                        principalTable: "quizzes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_bookmarks_tests_test_id",
                        column: x => x.test_id,
                        principalSchema: "assessment",
                        principalTable: "tests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_bookmarks_users_student_id",
                        column: x => x.student_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "notes",
                schema: "student_tools",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    student_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    class_id = table.Column<Guid>(type: "uuid", nullable: false),
                    body = table.Column<string>(type: "text", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notes", x => x.id);
                    table.CheckConstraint("ck_notes_body", "body ~ '[^[:space:]]' AND char_length(body) <= 5000");
                    table.CheckConstraint("ck_notes_updated_at", "updated_at >= created_at");
                    table.CheckConstraint("ck_notes_version", "version >= 1");
                    table.ForeignKey(
                        name: "fk_notes_classes_class_id",
                        column: x => x.class_id,
                        principalSchema: "academic",
                        principalTable: "classes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_notes_items_content_item_id",
                        column: x => x.content_item_id,
                        principalSchema: "content",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_notes_users_student_id",
                        column: x => x.student_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_bookmarks_class_id",
                schema: "student_tools",
                table: "bookmarks",
                column: "class_id");

            migrationBuilder.CreateIndex(
                name: "ix_bookmarks_content_item_id",
                schema: "student_tools",
                table: "bookmarks",
                column: "content_item_id");

            migrationBuilder.CreateIndex(
                name: "ix_bookmarks_quiz_id",
                schema: "student_tools",
                table: "bookmarks",
                column: "quiz_id");

            migrationBuilder.CreateIndex(
                name: "ix_bookmarks_student_id_class_id_created_at",
                schema: "student_tools",
                table: "bookmarks",
                columns: new[] { "student_id", "class_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_bookmarks_test_id",
                schema: "student_tools",
                table: "bookmarks",
                column: "test_id");

            migrationBuilder.CreateIndex(
                name: "ux_bookmarks_student_id_content_item_id",
                schema: "student_tools",
                table: "bookmarks",
                columns: new[] { "student_id", "content_item_id" },
                unique: true,
                filter: "content_item_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_bookmarks_student_id_quiz_id",
                schema: "student_tools",
                table: "bookmarks",
                columns: new[] { "student_id", "quiz_id" },
                unique: true,
                filter: "quiz_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_bookmarks_student_id_test_id",
                schema: "student_tools",
                table: "bookmarks",
                columns: new[] { "student_id", "test_id" },
                unique: true,
                filter: "test_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_notes_class_id",
                schema: "student_tools",
                table: "notes",
                column: "class_id");

            migrationBuilder.CreateIndex(
                name: "ix_notes_content_item_id",
                schema: "student_tools",
                table: "notes",
                column: "content_item_id");

            migrationBuilder.CreateIndex(
                name: "ix_notes_student_id_class_id_updated_at",
                schema: "student_tools",
                table: "notes",
                columns: new[] { "student_id", "class_id", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "ux_notes_student_id_content_item_id",
                schema: "student_tools",
                table: "notes",
                columns: new[] { "student_id", "content_item_id" },
                unique: true);

            migrationBuilder.Sql(StudentToolsSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(StudentToolsSql.DownGuard);
            migrationBuilder.Sql(StudentToolsSql.Down);

            migrationBuilder.DropTable(
                name: "bookmarks",
                schema: "student_tools");

            migrationBuilder.DropTable(
                name: "notes",
                schema: "student_tools");

            migrationBuilder.Sql("DROP SCHEMA student_tools RESTRICT;");
        }
    }
}
