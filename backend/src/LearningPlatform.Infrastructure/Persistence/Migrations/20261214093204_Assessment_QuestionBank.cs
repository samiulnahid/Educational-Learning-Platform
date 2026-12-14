using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Assessment_QuestionBank : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_items_content_type",
                schema: "content",
                table: "items");

            migrationBuilder.EnsureSchema(
                name: "assessment");

            migrationBuilder.CreateTable(
                name: "question_details",
                schema: "content",
                columns: table => new
                {
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    difficulty = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    tags = table.Column<string[]>(type: "text[]", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_question_details", x => x.version_id);
                    table.CheckConstraint("ck_question_details_difficulty", "difficulty IN ('Easy', 'Medium', 'Hard')");
                    table.CheckConstraint("ck_question_details_tags", "cardinality(tags) <= 10 AND array_position(tags, NULL) IS NULL");
                    table.ForeignKey(
                        name: "fk_question_details_versions_version_id",
                        column: x => x.version_id,
                        principalSchema: "content",
                        principalTable: "versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "question_explanations",
                schema: "content",
                columns: table => new
                {
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    language_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    text = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_question_explanations", x => new { x.version_id, x.language_code });
                    table.CheckConstraint("ck_question_explanations_text", "text ~ '[^[:space:]]' AND char_length(text) <= 5000");
                    table.ForeignKey(
                        name: "fk_question_explanations_languages_language_code",
                        column: x => x.language_code,
                        principalSchema: "platform",
                        principalTable: "languages",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_question_explanations_versions_version_id",
                        column: x => x.version_id,
                        principalSchema: "content",
                        principalTable: "versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "question_options",
                schema: "content",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    is_correct = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_question_options", x => x.id);
                    table.UniqueConstraint("ux_question_options_id_version_id", x => new { x.id, x.version_id });
                    table.CheckConstraint("ck_question_options_position", "position BETWEEN 1 AND 8");
                    table.ForeignKey(
                        name: "fk_question_options_versions_version_id",
                        column: x => x.version_id,
                        principalSchema: "content",
                        principalTable: "versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quizzes",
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
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    published_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quizzes", x => x.id);
                    table.CheckConstraint("ck_quizzes_anchor_columns", "(anchor_kind = 'Class' AND subject_id IS NULL AND chapter_id IS NULL AND topic_id IS NULL AND subtopic_id IS NULL) OR (anchor_kind = 'Subject' AND subject_id IS NOT NULL AND chapter_id IS NULL AND topic_id IS NULL AND subtopic_id IS NULL) OR (anchor_kind = 'Chapter' AND chapter_id IS NOT NULL AND subject_id IS NULL AND topic_id IS NULL AND subtopic_id IS NULL) OR (anchor_kind = 'Topic' AND topic_id IS NOT NULL AND subject_id IS NULL AND chapter_id IS NULL AND subtopic_id IS NULL) OR (anchor_kind = 'Subtopic' AND subtopic_id IS NOT NULL AND subject_id IS NULL AND chapter_id IS NULL AND topic_id IS NULL)");
                    table.CheckConstraint("ck_quizzes_anchor_kind", "anchor_kind IN ('Class', 'Subject', 'Chapter', 'Topic', 'Subtopic')");
                    table.CheckConstraint("ck_quizzes_status", "status IN ('Draft', 'Published', 'Archived')");
                    table.CheckConstraint("ck_quizzes_publisher_not_author", "published_by IS NULL OR published_by <> created_by");
                    table.CheckConstraint("ck_quizzes_status_fields", "(status = 'Draft' AND archived_at IS NULL AND published_by IS NULL) OR (status = 'Published' AND published_at IS NOT NULL AND published_by IS NOT NULL AND archived_at IS NULL) OR (status = 'Archived' AND archived_at IS NOT NULL AND published_by IS NULL)");
                    table.ForeignKey(
                        name: "fk_quizzes_chapters_chapter_id",
                        column: x => x.chapter_id,
                        principalSchema: "academic",
                        principalTable: "chapters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quizzes_classes_class_id",
                        column: x => x.class_id,
                        principalSchema: "academic",
                        principalTable: "classes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quizzes_subjects_subject_id",
                        column: x => x.subject_id,
                        principalSchema: "academic",
                        principalTable: "subjects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quizzes_subtopics_subtopic_id",
                        column: x => x.subtopic_id,
                        principalSchema: "academic",
                        principalTable: "subtopics",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quizzes_topics_topic_id",
                        column: x => x.topic_id,
                        principalSchema: "academic",
                        principalTable: "topics",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quizzes_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quizzes_users_published_by",
                        column: x => x.published_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "question_option_translations",
                schema: "content",
                columns: table => new
                {
                    option_id = table.Column<Guid>(type: "uuid", nullable: false),
                    language_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_question_option_translations", x => new { x.option_id, x.language_code });
                    table.CheckConstraint("ck_question_option_translations_text", "text ~ '[^[:space:]]' AND char_length(text) <= 1000");
                    table.ForeignKey(
                        name: "fk_question_option_translations_languages_language_code",
                        column: x => x.language_code,
                        principalSchema: "platform",
                        principalTable: "languages",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_question_option_translations_options",
                        columns: x => new { x.option_id, x.version_id },
                        principalSchema: "content",
                        principalTable: "question_options",
                        principalColumns: new[] { "id", "version_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quiz_attempts",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    quiz_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("pk_quiz_attempts", x => x.id);
                    table.CheckConstraint("ck_quiz_attempts_question_count", "question_count BETWEEN 1 AND 100");
                    table.CheckConstraint("ck_quiz_attempts_status", "status IN ('InProgress', 'Submitted')");
                    table.CheckConstraint("ck_quiz_attempts_status_fields", "(status = 'InProgress' AND correct_count IS NULL AND submitted_at IS NULL) OR (status = 'Submitted' AND correct_count BETWEEN 0 AND question_count AND submitted_at IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_quiz_attempts_classes_class_id",
                        column: x => x.class_id,
                        principalSchema: "academic",
                        principalTable: "classes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quiz_attempts_quizzes_quiz_id",
                        column: x => x.quiz_id,
                        principalSchema: "assessment",
                        principalTable: "quizzes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quiz_attempts_users_student_id",
                        column: x => x.student_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quiz_rules",
                schema: "assessment",
                columns: table => new
                {
                    quiz_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    difficulty = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    question_count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quiz_rules", x => new { x.quiz_id, x.position });
                    table.CheckConstraint("ck_quiz_rules_difficulty", "difficulty IS NULL OR difficulty IN ('Easy', 'Medium', 'Hard')");
                    table.CheckConstraint("ck_quiz_rules_position", "position BETWEEN 1 AND 10");
                    table.CheckConstraint("ck_quiz_rules_question_count", "question_count BETWEEN 1 AND 50");
                    table.ForeignKey(
                        name: "fk_quiz_rules_quizzes_quiz_id",
                        column: x => x.quiz_id,
                        principalSchema: "assessment",
                        principalTable: "quizzes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quiz_translations",
                schema: "assessment",
                columns: table => new
                {
                    quiz_id = table.Column<Guid>(type: "uuid", nullable: false),
                    language_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quiz_translations", x => new { x.quiz_id, x.language_code });
                    table.CheckConstraint("ck_quiz_translations_description", "description IS NULL OR (description ~ '[^[:space:]]' AND char_length(description) <= 2000)");
                    table.CheckConstraint("ck_quiz_translations_title", "title ~ '[^[:space:]]' AND char_length(title) <= 200");
                    table.ForeignKey(
                        name: "fk_quiz_translations_languages_language_code",
                        column: x => x.language_code,
                        principalSchema: "platform",
                        principalTable: "languages",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quiz_translations_quizzes_quiz_id",
                        column: x => x.quiz_id,
                        principalSchema: "assessment",
                        principalTable: "quizzes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "attempt_questions",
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
                    table.PrimaryKey("pk_attempt_questions", x => new { x.attempt_id, x.position });
                    table.CheckConstraint("ck_attempt_questions_answer", "(selected_option_ids IS NULL AND is_correct IS NULL) OR (selected_option_ids IS NOT NULL AND is_correct IS NOT NULL AND selected_option_ids <@ option_order AND cardinality(selected_option_ids) <= 8)");
                    table.CheckConstraint("ck_attempt_questions_option_order", "cardinality(option_order) >= 2 AND cardinality(option_order) <= 8 AND array_position(option_order, NULL::uuid) IS NULL");
                    table.CheckConstraint("ck_attempt_questions_position", "position BETWEEN 1 AND 100");
                    table.ForeignKey(
                        name: "fk_attempt_questions_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "content",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_attempt_questions_quiz_attempts_attempt_id",
                        column: x => x.attempt_id,
                        principalSchema: "assessment",
                        principalTable: "quiz_attempts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_attempt_questions_versions_version_id",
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
                values: new object[] { new Guid("00000000-0000-7000-8000-000000000116"), "quiz.manage", "Configure and publish practice quizzes.", "quiz", true });

            migrationBuilder.InsertData(
                schema: "identity",
                table: "permission_role_eligibility",
                columns: new[] { "permission_id", "role_id" },
                values: new object[] { new Guid("00000000-0000-7000-8000-000000000116"), new Guid("00000000-0000-7000-8000-000000000002") });

            migrationBuilder.AddCheckConstraint(
                name: "ck_items_content_type",
                schema: "content",
                table: "items",
                sql: "content_type IN ('TextNote', 'McqQuestion')");

            migrationBuilder.CreateIndex(
                name: "ix_attempt_questions_item_id",
                schema: "assessment",
                table: "attempt_questions",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "ix_attempt_questions_version_id",
                schema: "assessment",
                table: "attempt_questions",
                column: "version_id");

            migrationBuilder.CreateIndex(
                name: "ux_attempt_questions_attempt_id_item_id",
                schema: "assessment",
                table: "attempt_questions",
                columns: new[] { "attempt_id", "item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_question_details_tags",
                schema: "content",
                table: "question_details",
                column: "tags")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "ix_question_explanations_language_code",
                schema: "content",
                table: "question_explanations",
                column: "language_code");

            migrationBuilder.CreateIndex(
                name: "ix_question_option_translations_language_code",
                schema: "content",
                table: "question_option_translations",
                column: "language_code");

            migrationBuilder.CreateIndex(
                name: "ix_question_option_translations_option_id_version_id",
                schema: "content",
                table: "question_option_translations",
                columns: new[] { "option_id", "version_id" });

            migrationBuilder.CreateIndex(
                name: "ix_question_option_translations_version_id",
                schema: "content",
                table: "question_option_translations",
                column: "version_id");

            migrationBuilder.CreateIndex(
                name: "ux_question_options_version_id_position",
                schema: "content",
                table: "question_options",
                columns: new[] { "version_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_quiz_attempts_class_id",
                schema: "assessment",
                table: "quiz_attempts",
                column: "class_id");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_attempts_student_id_quiz_id_submitted_at",
                schema: "assessment",
                table: "quiz_attempts",
                columns: new[] { "student_id", "quiz_id", "submitted_at" });

            migrationBuilder.CreateIndex(
                name: "ux_quiz_attempts_quiz_id_student_id_in_progress",
                schema: "assessment",
                table: "quiz_attempts",
                columns: new[] { "quiz_id", "student_id" },
                unique: true,
                filter: "status = 'InProgress'");

            migrationBuilder.CreateIndex(
                name: "ix_quiz_translations_language_code",
                schema: "assessment",
                table: "quiz_translations",
                column: "language_code");

            migrationBuilder.CreateIndex(
                name: "ix_quizzes_chapter_id",
                schema: "assessment",
                table: "quizzes",
                column: "chapter_id");

            migrationBuilder.CreateIndex(
                name: "ix_quizzes_class_id",
                schema: "assessment",
                table: "quizzes",
                column: "class_id");

            migrationBuilder.CreateIndex(
                name: "ix_quizzes_created_by",
                schema: "assessment",
                table: "quizzes",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_quizzes_published_by",
                schema: "assessment",
                table: "quizzes",
                column: "published_by");

            migrationBuilder.CreateIndex(
                name: "ix_quizzes_subject_id",
                schema: "assessment",
                table: "quizzes",
                column: "subject_id");

            migrationBuilder.CreateIndex(
                name: "ix_quizzes_subtopic_id",
                schema: "assessment",
                table: "quizzes",
                column: "subtopic_id");

            migrationBuilder.CreateIndex(
                name: "ix_quizzes_topic_id",
                schema: "assessment",
                table: "quizzes",
                column: "topic_id");

            // The cross-row invariants (triggers, composite keys) of the question bank and the assessment schema.
            migrationBuilder.Sql(AssessmentQuestionBankSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Refused while questions or quizzes exist (never deleted); then the SQL objects and the permission's grants.
            migrationBuilder.Sql(AssessmentQuestionBankSql.DownGuard);
            migrationBuilder.Sql(AssessmentQuestionBankSql.Down);

            migrationBuilder.DropTable(
                name: "attempt_questions",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "question_details",
                schema: "content");

            migrationBuilder.DropTable(
                name: "question_explanations",
                schema: "content");

            migrationBuilder.DropTable(
                name: "question_option_translations",
                schema: "content");

            migrationBuilder.DropTable(
                name: "quiz_rules",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "quiz_translations",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "quiz_attempts",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "question_options",
                schema: "content");

            migrationBuilder.DropTable(
                name: "quizzes",
                schema: "assessment");

            migrationBuilder.DropCheckConstraint(
                name: "ck_items_content_type",
                schema: "content",
                table: "items");

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permission_role_eligibility",
                keyColumns: new[] { "permission_id", "role_id" },
                keyValues: new object[] { new Guid("00000000-0000-7000-8000-000000000116"), new Guid("00000000-0000-7000-8000-000000000002") });

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-000000000116"));

            migrationBuilder.AddCheckConstraint(
                name: "ck_items_content_type",
                schema: "content",
                table: "items",
                sql: "content_type IN ('TextNote')");

            migrationBuilder.Sql("DROP SCHEMA assessment RESTRICT;");
        }
    }
}
