using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Content_Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "content");

            migrationBuilder.CreateTable(
                name: "items",
                schema: "content",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    class_id = table.Column<Guid>(type: "uuid", nullable: false),
                    anchor_kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: true),
                    chapter_id = table.Column<Guid>(type: "uuid", nullable: true),
                    topic_id = table.Column<Guid>(type: "uuid", nullable: true),
                    subtopic_id = table.Column<Guid>(type: "uuid", nullable: true),
                    content_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    published_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    archived_by = table.Column<Guid>(type: "uuid", nullable: true),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    published_state = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, defaultValue: "Published")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_items", x => x.id);
                    table.CheckConstraint("ck_items_anchor_columns", "(anchor_kind = 'Class' AND subject_id IS NULL AND chapter_id IS NULL AND topic_id IS NULL AND subtopic_id IS NULL) OR (anchor_kind = 'Subject' AND subject_id IS NOT NULL AND chapter_id IS NULL AND topic_id IS NULL AND subtopic_id IS NULL) OR (anchor_kind = 'Chapter' AND chapter_id IS NOT NULL AND subject_id IS NULL AND topic_id IS NULL AND subtopic_id IS NULL) OR (anchor_kind = 'Topic' AND topic_id IS NOT NULL AND subject_id IS NULL AND chapter_id IS NULL AND subtopic_id IS NULL) OR (anchor_kind = 'Subtopic' AND subtopic_id IS NOT NULL AND subject_id IS NULL AND chapter_id IS NULL AND topic_id IS NULL)");
                    table.CheckConstraint("ck_items_anchor_kind", "anchor_kind IN ('Class', 'Subject', 'Chapter', 'Topic', 'Subtopic')");
                    table.CheckConstraint("ck_items_archived", "(status = 'Active' AND archived_at IS NULL AND archived_by IS NULL) OR (status = 'Archived' AND archived_at IS NOT NULL AND archived_by IS NOT NULL AND published_version_id IS NULL)");
                    table.CheckConstraint("ck_items_content_type", "content_type IN ('TextNote')");
                    table.CheckConstraint("ck_items_published_state", "published_state = 'Published'");
                    table.CheckConstraint("ck_items_status", "status IN ('Active', 'Archived')");
                    table.ForeignKey(
                        name: "fk_items_chapters_chapter_id",
                        column: x => x.chapter_id,
                        principalSchema: "academic",
                        principalTable: "chapters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_items_classes_class_id",
                        column: x => x.class_id,
                        principalSchema: "academic",
                        principalTable: "classes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_items_subjects_subject_id",
                        column: x => x.subject_id,
                        principalSchema: "academic",
                        principalTable: "subjects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_items_subtopics_subtopic_id",
                        column: x => x.subtopic_id,
                        principalSchema: "academic",
                        principalTable: "subtopics",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_items_topics_topic_id",
                        column: x => x.topic_id,
                        principalSchema: "academic",
                        principalTable: "topics",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_items_users_archived_by",
                        column: x => x.archived_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_items_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "version_decisions",
                schema: "content",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_version_decisions", x => x.id);
                    table.CheckConstraint("ck_version_decisions_actor_not_author", "actor_id <> author_id");
                    table.CheckConstraint("ck_version_decisions_kind", "kind IN ('Approved', 'RevisionRequested', 'Restored')");
                    table.CheckConstraint("ck_version_decisions_text", "(kind = 'Approved' AND text IS NULL) OR (kind IN ('RevisionRequested', 'Restored') AND text IS NOT NULL AND text ~ '[^[:space:]]' AND char_length(text) <= 2000)");
                    table.ForeignKey(
                        name: "fk_version_decisions_users_actor_id",
                        column: x => x.actor_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "versions",
                schema: "content",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    state = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_version_id = table.Column<Guid>(type: "uuid", nullable: true),
                    required_language_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    retracted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    withdrawn_by = table.Column<Guid>(type: "uuid", nullable: true),
                    withdrawn_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    withdrawal_reason_category = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    withdrawal_reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    archived_by = table.Column<Guid>(type: "uuid", nullable: true),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    approval_decision_id = table.Column<Guid>(type: "uuid", nullable: true),
                    revision_decision_id = table.Column<Guid>(type: "uuid", nullable: true),
                    restore_decision_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    approval_kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, defaultValue: "Approved"),
                    restore_kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, defaultValue: "Restored"),
                    revision_kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, defaultValue: "RevisionRequested")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_versions", x => x.id);
                    table.CheckConstraint("ck_versions_decision_kinds", "approval_kind = 'Approved' AND revision_kind = 'RevisionRequested' AND restore_kind = 'Restored'");
                    table.CheckConstraint("ck_versions_number", "number >= 1");
                    table.CheckConstraint("ck_versions_state", "state IN ('Draft', 'Submitted', 'Retracted', 'RevisionRequested', 'Published', 'Superseded', 'Withdrawn', 'Archived')");
                    table.CheckConstraint("ck_versions_state_fields", "(state = 'Draft' AND submitted_at IS NULL AND required_language_code IS NULL AND approval_decision_id IS NULL AND revision_decision_id IS NULL AND restore_decision_id IS NULL AND retracted_at IS NULL AND published_at IS NULL AND superseded_at IS NULL AND withdrawn_at IS NULL AND archived_at IS NULL) OR (state = 'Submitted' AND submitted_at IS NOT NULL AND required_language_code IS NOT NULL AND approval_decision_id IS NULL AND revision_decision_id IS NULL AND retracted_at IS NULL AND published_at IS NULL AND withdrawn_at IS NULL AND archived_at IS NULL) OR (state = 'Retracted' AND submitted_at IS NOT NULL AND retracted_at IS NOT NULL AND approval_decision_id IS NULL AND revision_decision_id IS NULL AND published_at IS NULL AND withdrawn_at IS NULL AND archived_at IS NULL) OR (state = 'RevisionRequested' AND submitted_at IS NOT NULL AND revision_decision_id IS NOT NULL AND approval_decision_id IS NULL AND published_at IS NULL AND withdrawn_at IS NULL AND archived_at IS NULL) OR (state = 'Published' AND submitted_at IS NOT NULL AND approval_decision_id IS NOT NULL AND revision_decision_id IS NULL AND published_at IS NOT NULL AND withdrawn_at IS NULL AND archived_at IS NULL) OR (state = 'Superseded' AND approval_decision_id IS NOT NULL AND revision_decision_id IS NULL AND published_at IS NOT NULL AND superseded_at IS NOT NULL AND withdrawn_at IS NULL AND archived_at IS NULL) OR (state = 'Withdrawn' AND approval_decision_id IS NOT NULL AND revision_decision_id IS NULL AND published_at IS NOT NULL AND withdrawn_at IS NOT NULL AND withdrawn_by IS NOT NULL AND withdrawal_reason_category IS NOT NULL AND withdrawal_reason IS NOT NULL AND archived_at IS NULL) OR (state = 'Archived' AND archived_at IS NOT NULL AND archived_by IS NOT NULL AND approval_decision_id IS NULL AND revision_decision_id IS NULL AND published_at IS NULL AND withdrawn_at IS NULL AND (submitted_at IS NULL OR retracted_at IS NOT NULL))");
                    table.CheckConstraint("ck_versions_withdrawal_category", "withdrawal_reason_category IS NULL OR withdrawal_reason_category IN ('FactualError', 'Inappropriate', 'Copyright', 'Other')");
                    table.CheckConstraint("ck_versions_withdrawal_reason", "withdrawal_reason IS NULL OR (withdrawal_reason ~ '[^[:space:]]' AND char_length(withdrawal_reason) <= 2000)");
                    table.ForeignKey(
                        name: "fk_versions_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "content",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_versions_languages_required_language_code",
                        column: x => x.required_language_code,
                        principalSchema: "platform",
                        principalTable: "languages",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_versions_users_archived_by",
                        column: x => x.archived_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_versions_users_author_id",
                        column: x => x.author_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_versions_users_withdrawn_by",
                        column: x => x.withdrawn_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "text_note_translations",
                schema: "content",
                columns: table => new
                {
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    language_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    body = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_text_note_translations", x => new { x.version_id, x.language_code });
                    table.CheckConstraint("ck_text_note_translations_body", "body ~ '[^[:space:]]' AND char_length(body) <= 50000");
                    table.CheckConstraint("ck_text_note_translations_title", "title ~ '[^[:space:]]'");
                    table.ForeignKey(
                        name: "fk_text_note_translations_languages_language_code",
                        column: x => x.language_code,
                        principalSchema: "platform",
                        principalTable: "languages",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_text_note_translations_versions_version_id",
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
                    { new Guid("00000000-0000-7000-8000-000000000112"), "content.author", "Author learning content.", "content", true },
                    { new Guid("00000000-0000-7000-8000-000000000113"), "content.review", "Review, approve and publish learning content.", "content", true },
                    { new Guid("00000000-0000-7000-8000-000000000114"), "content.withdraw", "Withdraw published learning content and archive content items.", "content", true }
                });

            migrationBuilder.InsertData(
                schema: "identity",
                table: "permission_role_eligibility",
                columns: new[] { "permission_id", "role_id" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-7000-8000-000000000112"), new Guid("00000000-0000-7000-8000-000000000002") },
                    { new Guid("00000000-0000-7000-8000-000000000113"), new Guid("00000000-0000-7000-8000-000000000002") },
                    { new Guid("00000000-0000-7000-8000-000000000114"), new Guid("00000000-0000-7000-8000-000000000002") }
                });

            migrationBuilder.CreateIndex(
                name: "ix_items_archived_by",
                schema: "content",
                table: "items",
                column: "archived_by");

            migrationBuilder.CreateIndex(
                name: "ix_items_chapter_id",
                schema: "content",
                table: "items",
                column: "chapter_id");

            migrationBuilder.CreateIndex(
                name: "ix_items_class_id",
                schema: "content",
                table: "items",
                column: "class_id");

            migrationBuilder.CreateIndex(
                name: "ix_items_created_by",
                schema: "content",
                table: "items",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_items_published_version_id",
                schema: "content",
                table: "items",
                column: "published_version_id");

            migrationBuilder.CreateIndex(
                name: "ix_items_subject_id",
                schema: "content",
                table: "items",
                column: "subject_id");

            migrationBuilder.CreateIndex(
                name: "ix_items_subtopic_id",
                schema: "content",
                table: "items",
                column: "subtopic_id");

            migrationBuilder.CreateIndex(
                name: "ix_items_topic_id",
                schema: "content",
                table: "items",
                column: "topic_id");

            migrationBuilder.CreateIndex(
                name: "ix_text_note_translations_language_code",
                schema: "content",
                table: "text_note_translations",
                column: "language_code");

            migrationBuilder.CreateIndex(
                name: "ix_version_decisions_actor_id",
                schema: "content",
                table: "version_decisions",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "ux_version_decisions_version_id_outcome",
                schema: "content",
                table: "version_decisions",
                column: "version_id",
                unique: true,
                filter: "kind IN ('Approved', 'RevisionRequested')");

            migrationBuilder.CreateIndex(
                name: "ix_versions_archived_by",
                schema: "content",
                table: "versions",
                column: "archived_by");

            migrationBuilder.CreateIndex(
                name: "ix_versions_author_id",
                schema: "content",
                table: "versions",
                column: "author_id");

            migrationBuilder.CreateIndex(
                name: "ix_versions_required_language_code",
                schema: "content",
                table: "versions",
                column: "required_language_code");

            migrationBuilder.CreateIndex(
                name: "ix_versions_withdrawn_by",
                schema: "content",
                table: "versions",
                column: "withdrawn_by");

            migrationBuilder.CreateIndex(
                name: "ux_versions_item_id_number",
                schema: "content",
                table: "versions",
                columns: new[] { "item_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_versions_item_id_open",
                schema: "content",
                table: "versions",
                column: "item_id",
                unique: true,
                filter: "state IN ('Draft', 'Submitted')");

            migrationBuilder.CreateIndex(
                name: "ux_versions_item_id_published",
                schema: "content",
                table: "versions",
                column: "item_id",
                unique: true,
                filter: "state = 'Published'");

            // The cross-row and cross-table invariants (see ContentInitialSql).
            migrationBuilder.Sql(ContentInitialSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ContentInitialSql.Down);

            migrationBuilder.DropTable(
                name: "text_note_translations",
                schema: "content");

            migrationBuilder.DropTable(
                name: "version_decisions",
                schema: "content");

            migrationBuilder.DropTable(
                name: "versions",
                schema: "content");

            migrationBuilder.DropTable(
                name: "items",
                schema: "content");

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permission_role_eligibility",
                keyColumns: new[] { "permission_id", "role_id" },
                keyValues: new object[] { new Guid("00000000-0000-7000-8000-000000000112"), new Guid("00000000-0000-7000-8000-000000000002") });

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permission_role_eligibility",
                keyColumns: new[] { "permission_id", "role_id" },
                keyValues: new object[] { new Guid("00000000-0000-7000-8000-000000000113"), new Guid("00000000-0000-7000-8000-000000000002") });

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permission_role_eligibility",
                keyColumns: new[] { "permission_id", "role_id" },
                keyValues: new object[] { new Guid("00000000-0000-7000-8000-000000000114"), new Guid("00000000-0000-7000-8000-000000000002") });

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-000000000112"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-000000000113"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-000000000114"));

            migrationBuilder.Sql("DROP SCHEMA content RESTRICT;");
        }
    }
}
