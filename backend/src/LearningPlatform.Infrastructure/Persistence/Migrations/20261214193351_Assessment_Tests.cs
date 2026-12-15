using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Assessment_Tests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "reserved_questions",
                schema: "assessment",
                columns: table => new
                {
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_reserved = table.Column<bool>(type: "boolean", nullable: false),
                    changed_by = table.Column<Guid>(type: "uuid", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reserved_questions", x => x.item_id);
                    table.ForeignKey(
                        name: "fk_reserved_questions_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "content",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_reserved_questions_users_changed_by",
                        column: x => x.changed_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tests",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    class_id = table.Column<Guid>(type: "uuid", nullable: false),
                    anchor_kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: true),
                    chapter_id = table.Column<Guid>(type: "uuid", nullable: true),
                    topic_id = table.Column<Guid>(type: "uuid", nullable: true),
                    subtopic_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    is_preview = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    duration_minutes = table.Column<int>(type: "integer", nullable: false),
                    opens_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closes_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    max_attempts = table.Column<int>(type: "integer", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    published_by = table.Column<Guid>(type: "uuid", nullable: true),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tests", x => x.id);
                    table.CheckConstraint("ck_tests_anchor_columns", "(anchor_kind = 'Class' AND subject_id IS NULL AND chapter_id IS NULL AND topic_id IS NULL AND subtopic_id IS NULL) OR (anchor_kind = 'Subject' AND subject_id IS NOT NULL AND chapter_id IS NULL AND topic_id IS NULL AND subtopic_id IS NULL) OR (anchor_kind = 'Chapter' AND chapter_id IS NOT NULL AND subject_id IS NULL AND topic_id IS NULL AND subtopic_id IS NULL) OR (anchor_kind = 'Topic' AND topic_id IS NOT NULL AND subject_id IS NULL AND chapter_id IS NULL AND subtopic_id IS NULL) OR (anchor_kind = 'Subtopic' AND subtopic_id IS NOT NULL AND subject_id IS NULL AND chapter_id IS NULL AND topic_id IS NULL)");
                    table.CheckConstraint("ck_tests_anchor_kind", "anchor_kind IN ('Class', 'Subject', 'Chapter', 'Topic', 'Subtopic')");
                    table.CheckConstraint("ck_tests_duration_minutes", "duration_minutes >= 1 AND duration_minutes <= 600");
                    table.CheckConstraint("ck_tests_max_attempts", "max_attempts >= 1 AND max_attempts <= 10");
                    table.CheckConstraint("ck_tests_preview_published", "NOT is_preview OR status = 'Published'");
                    table.CheckConstraint("ck_tests_publisher_not_author", "published_by IS NULL OR published_by <> created_by");
                    table.CheckConstraint("ck_tests_status", "status IN ('Draft', 'Published', 'Archived')");
                    table.CheckConstraint("ck_tests_status_fields", "(status = 'Draft' AND archived_at IS NULL AND published_by IS NULL) OR (status = 'Published' AND published_at IS NOT NULL AND published_by IS NOT NULL AND archived_at IS NULL) OR (status = 'Archived' AND archived_at IS NOT NULL AND published_by IS NULL)");
                    table.CheckConstraint("ck_tests_window", "opens_at < closes_at");
                    table.ForeignKey(
                        name: "fk_tests_chapters_chapter_id",
                        column: x => x.chapter_id,
                        principalSchema: "academic",
                        principalTable: "chapters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_tests_classes_class_id",
                        column: x => x.class_id,
                        principalSchema: "academic",
                        principalTable: "classes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_tests_subjects_subject_id",
                        column: x => x.subject_id,
                        principalSchema: "academic",
                        principalTable: "subjects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_tests_subtopics_subtopic_id",
                        column: x => x.subtopic_id,
                        principalSchema: "academic",
                        principalTable: "subtopics",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_tests_topics_topic_id",
                        column: x => x.topic_id,
                        principalSchema: "academic",
                        principalTable: "topics",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_tests_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_tests_users_published_by",
                        column: x => x.published_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "test_attempts",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    test_id = table.Column<Guid>(type: "uuid", nullable: false),
                    student_id = table.Column<Guid>(type: "uuid", nullable: false),
                    class_id = table.Column<Guid>(type: "uuid", nullable: false),
                    attempt_number = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    question_count = table.Column<int>(type: "integer", nullable: false),
                    correct_count = table.Column<int>(type: "integer", nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deadline_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_test_attempts", x => x.id);
                    table.CheckConstraint("ck_test_attempts_attempt_number", "attempt_number >= 1 AND attempt_number <= 10");
                    table.CheckConstraint("ck_test_attempts_deadline", "deadline_at > started_at");
                    table.CheckConstraint("ck_test_attempts_question_count", "question_count >= 1 AND question_count <= 100");
                    table.CheckConstraint("ck_test_attempts_status", "status IN ('InProgress', 'Submitted', 'Expired')");
                    table.CheckConstraint("ck_test_attempts_status_fields", "(status = 'InProgress' AND correct_count IS NULL AND finished_at IS NULL) OR (status = 'Submitted' AND correct_count >= 0 AND correct_count <= question_count AND finished_at >= started_at AND finished_at < deadline_at) OR (status = 'Expired' AND correct_count >= 0 AND correct_count <= question_count AND finished_at = deadline_at)");
                    table.ForeignKey(
                        name: "fk_test_attempts_classes_class_id",
                        column: x => x.class_id,
                        principalSchema: "academic",
                        principalTable: "classes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_test_attempts_tests_test_id",
                        column: x => x.test_id,
                        principalSchema: "assessment",
                        principalTable: "tests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_test_attempts_users_student_id",
                        column: x => x.student_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "test_questions",
                schema: "assessment",
                columns: table => new
                {
                    test_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_test_questions", x => new { x.test_id, x.position });
                    table.CheckConstraint("ck_test_questions_position", "position >= 1 AND position <= 100");
                    table.ForeignKey(
                        name: "fk_test_questions_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "content",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_test_questions_tests_test_id",
                        column: x => x.test_id,
                        principalSchema: "assessment",
                        principalTable: "tests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_test_questions_versions_version_id",
                        column: x => x.version_id,
                        principalSchema: "content",
                        principalTable: "versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "test_translations",
                schema: "assessment",
                columns: table => new
                {
                    test_id = table.Column<Guid>(type: "uuid", nullable: false),
                    language_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_test_translations", x => new { x.test_id, x.language_code });
                    table.CheckConstraint("ck_test_translations_description", "description IS NULL OR (description ~ '[^[:space:]]' AND char_length(description) <= 2000)");
                    table.CheckConstraint("ck_test_translations_title", "title ~ '[^[:space:]]' AND char_length(title) <= 200");
                    table.ForeignKey(
                        name: "fk_test_translations_languages_language_code",
                        column: x => x.language_code,
                        principalSchema: "platform",
                        principalTable: "languages",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_test_translations_tests_test_id",
                        column: x => x.test_id,
                        principalSchema: "assessment",
                        principalTable: "tests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "test_attempt_answers",
                schema: "assessment",
                columns: table => new
                {
                    attempt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    test_id = table.Column<Guid>(type: "uuid", nullable: false),
                    question_position = table.Column<int>(type: "integer", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    option_order = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    selected_option_ids = table.Column<Guid[]>(type: "uuid[]", nullable: true),
                    is_correct = table.Column<bool>(type: "boolean", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_test_attempt_answers", x => new { x.attempt_id, x.position });
                    table.CheckConstraint("ck_test_attempt_answers_option_order", "cardinality(option_order) >= 2 AND cardinality(option_order) <= 8 AND array_position(option_order, NULL::uuid) IS NULL");
                    table.CheckConstraint("ck_test_attempt_answers_position", "position >= 1 AND position <= 100");
                    table.CheckConstraint("ck_test_attempt_answers_selection", "selected_option_ids IS NULL OR (selected_option_ids <@ option_order AND cardinality(selected_option_ids) >= 1 AND cardinality(selected_option_ids) <= 8)");
                    table.ForeignKey(
                        name: "fk_test_attempt_answers_test_attempts_attempt_id",
                        column: x => x.attempt_id,
                        principalSchema: "assessment",
                        principalTable: "test_attempts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_test_attempt_answers_tests_test_id",
                        column: x => x.test_id,
                        principalSchema: "assessment",
                        principalTable: "tests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_test_attempt_answers_versions_version_id",
                        column: x => x.version_id,
                        principalSchema: "content",
                        principalTable: "versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "identity",
                table: "permissions",
                columns: new[] { "id", "code", "description", "group", "is_delegable" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-7000-8000-000000000117"), "exam.manage", "Schedule, reserve questions for and publish timed tests.", "exam", true },
                    { new Guid("00000000-0000-7000-8000-000000000118"), "exam.grade", "Grade written test answers.", "exam", true }
                });

            migrationBuilder.InsertData(
                schema: "identity",
                table: "permission_role_eligibility",
                columns: new[] { "permission_id", "role_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-7000-8000-000000000117"), new Guid("00000000-0000-7000-8000-000000000002") },
                    { new Guid("00000000-0000-7000-8000-000000000118"), new Guid("00000000-0000-7000-8000-000000000002") }
                });

            migrationBuilder.CreateIndex(
                name: "ix_reserved_questions_changed_by",
                schema: "assessment",
                table: "reserved_questions",
                column: "changed_by");

            migrationBuilder.CreateIndex(
                name: "ix_test_attempt_answers_test_id_question_position_version_id",
                schema: "assessment",
                table: "test_attempt_answers",
                columns: new[] { "test_id", "question_position", "version_id" });

            migrationBuilder.CreateIndex(
                name: "ix_test_attempt_answers_version_id",
                schema: "assessment",
                table: "test_attempt_answers",
                column: "version_id");

            migrationBuilder.CreateIndex(
                name: "ux_test_attempt_answers_attempt_id_question_position",
                schema: "assessment",
                table: "test_attempt_answers",
                columns: new[] { "attempt_id", "question_position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_test_attempts_class_id",
                schema: "assessment",
                table: "test_attempts",
                column: "class_id");

            migrationBuilder.CreateIndex(
                name: "ix_test_attempts_student_id",
                schema: "assessment",
                table: "test_attempts",
                column: "student_id");

            migrationBuilder.CreateIndex(
                name: "ux_test_attempts_test_id_student_id_attempt_number",
                schema: "assessment",
                table: "test_attempts",
                columns: new[] { "test_id", "student_id", "attempt_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_test_attempts_test_id_student_id_in_progress",
                schema: "assessment",
                table: "test_attempts",
                columns: new[] { "test_id", "student_id" },
                unique: true,
                filter: "status = 'InProgress'");

            migrationBuilder.CreateIndex(
                name: "ix_test_questions_item_id",
                schema: "assessment",
                table: "test_questions",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "ix_test_questions_version_id",
                schema: "assessment",
                table: "test_questions",
                column: "version_id");

            migrationBuilder.CreateIndex(
                name: "ux_test_questions_test_id_item_id",
                schema: "assessment",
                table: "test_questions",
                columns: new[] { "test_id", "item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_test_questions_test_id_position_version_id",
                schema: "assessment",
                table: "test_questions",
                columns: new[] { "test_id", "position", "version_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_test_translations_language_code",
                schema: "assessment",
                table: "test_translations",
                column: "language_code");

            migrationBuilder.CreateIndex(
                name: "ix_tests_chapter_id",
                schema: "assessment",
                table: "tests",
                column: "chapter_id");

            migrationBuilder.CreateIndex(
                name: "ix_tests_class_id",
                schema: "assessment",
                table: "tests",
                column: "class_id");

            migrationBuilder.CreateIndex(
                name: "ix_tests_created_by",
                schema: "assessment",
                table: "tests",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_tests_published_by",
                schema: "assessment",
                table: "tests",
                column: "published_by");

            migrationBuilder.CreateIndex(
                name: "ix_tests_subject_id",
                schema: "assessment",
                table: "tests",
                column: "subject_id");

            migrationBuilder.CreateIndex(
                name: "ix_tests_subtopic_id",
                schema: "assessment",
                table: "tests",
                column: "subtopic_id");

            migrationBuilder.CreateIndex(
                name: "ix_tests_topic_id",
                schema: "assessment",
                table: "tests",
                column: "topic_id");

            // The cross-row invariants, the composite keys and the L5 practice exclusion of reserved questions.
            migrationBuilder.Sql(AssessmentTestsSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Refused while tests or reservations exist (never deleted); then the SQL objects and the permissions' grants.
            migrationBuilder.Sql(AssessmentTestsSql.DownGuard);
            migrationBuilder.Sql(AssessmentTestsSql.Down);

            migrationBuilder.DropTable(
                name: "reserved_questions",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "test_attempt_answers",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "test_questions",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "test_translations",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "test_attempts",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "tests",
                schema: "assessment");

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permission_role_eligibility",
                keyColumns: new[] { "permission_id", "role_id" },
                keyValues: new object[] { new Guid("00000000-0000-7000-8000-000000000117"), new Guid("00000000-0000-7000-8000-000000000002") });

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permission_role_eligibility",
                keyColumns: new[] { "permission_id", "role_id" },
                keyValues: new object[] { new Guid("00000000-0000-7000-8000-000000000118"), new Guid("00000000-0000-7000-8000-000000000002") });

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-000000000117"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-000000000118"));
        }
    }
}
