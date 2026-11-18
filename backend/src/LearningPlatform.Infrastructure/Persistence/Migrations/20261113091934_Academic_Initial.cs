using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Academic_Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "academic");

            migrationBuilder.CreateTable(
                name: "classes",
                schema: "academic",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    grade = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_classes", x => x.id);
                    table.CheckConstraint("ck_classes_grade", "grade BETWEEN 5 AND 12");
                });

            migrationBuilder.CreateTable(
                name: "curriculum_editions",
                schema: "academic",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    board = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    stream = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    primary_language_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_provisional = table.Column<bool>(type: "boolean", nullable: false),
                    official_title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    official_year = table.Column<short>(type: "smallint", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_curriculum_editions", x => x.id);
                    table.CheckConstraint("ck_curriculum_editions_board", "board IN ('NCTB')");
                    table.CheckConstraint("ck_curriculum_editions_code", "code ~ '^[A-Z0-9][A-Z0-9-]{0,49}$'");
                    table.CheckConstraint("ck_curriculum_editions_official_year", "official_year IS NULL OR official_year BETWEEN 2000 AND 2100");
                    table.CheckConstraint("ck_curriculum_editions_status", "status IN ('Active', 'Retired')");
                    table.CheckConstraint("ck_curriculum_editions_stream", "stream IN ('BanglaVersion')");
                    table.CheckConstraint("ck_curriculum_editions_verified", "is_provisional OR official_title IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_curriculum_editions_languages_primary_language_code",
                        column: x => x.primary_language_code,
                        principalSchema: "platform",
                        principalTable: "languages",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "subjects",
                schema: "academic",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    edition_id = table.Column<Guid>(type: "uuid", nullable: false),
                    class_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "Draft"),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    first_published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_subjects", x => x.id);
                    table.CheckConstraint("ck_subjects_code", "code ~ '^[A-Z0-9][A-Z0-9-]{0,29}$'");
                    table.CheckConstraint("ck_subjects_deleted_never_published", "is_deleted = false OR (first_published_at IS NULL AND status <> 'Published')");
                    table.CheckConstraint("ck_subjects_deleted_state", "(is_deleted = false AND deleted_at IS NULL AND deleted_by IS NULL) OR (is_deleted = true AND deleted_at IS NOT NULL)");
                    table.CheckConstraint("ck_subjects_display_order", "display_order >= 1");
                    table.CheckConstraint("ck_subjects_published", "status <> 'Published' OR (published_at IS NOT NULL AND first_published_at IS NOT NULL)");
                    table.CheckConstraint("ck_subjects_status", "status IN ('Draft', 'Published', 'Archived')");
                    table.ForeignKey(
                        name: "fk_subjects_classes_class_id",
                        column: x => x.class_id,
                        principalSchema: "academic",
                        principalTable: "classes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_subjects_curriculum_editions_edition_id",
                        column: x => x.edition_id,
                        principalSchema: "academic",
                        principalTable: "curriculum_editions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "chapters",
                schema: "academic",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "Draft"),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    first_published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chapters", x => x.id);
                    table.CheckConstraint("ck_chapters_deleted_never_published", "is_deleted = false OR (first_published_at IS NULL AND status <> 'Published')");
                    table.CheckConstraint("ck_chapters_deleted_state", "(is_deleted = false AND deleted_at IS NULL AND deleted_by IS NULL) OR (is_deleted = true AND deleted_at IS NOT NULL)");
                    table.CheckConstraint("ck_chapters_display_order", "display_order >= 1");
                    table.CheckConstraint("ck_chapters_published", "status <> 'Published' OR (published_at IS NOT NULL AND first_published_at IS NOT NULL)");
                    table.CheckConstraint("ck_chapters_status", "status IN ('Draft', 'Published', 'Archived')");
                    table.ForeignKey(
                        name: "fk_chapters_subjects_subject_id",
                        column: x => x.subject_id,
                        principalSchema: "academic",
                        principalTable: "subjects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "subject_groups",
                schema: "academic",
                columns: table => new
                {
                    subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                    group_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_subject_groups", x => new { x.subject_id, x.group_code });
                    table.CheckConstraint("ck_subject_groups_group_code", "group_code IN ('Science', 'BusinessStudies', 'Humanities')");
                    table.ForeignKey(
                        name: "fk_subject_groups_subjects_subject_id",
                        column: x => x.subject_id,
                        principalSchema: "academic",
                        principalTable: "subjects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "subject_translations",
                schema: "academic",
                columns: table => new
                {
                    language_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_subject_translations", x => new { x.subject_id, x.language_code });
                    table.CheckConstraint("ck_subject_translations_name", "name ~ '[^[:space:]]'");
                    table.ForeignKey(
                        name: "fk_subject_translations_languages_language_code",
                        column: x => x.language_code,
                        principalSchema: "platform",
                        principalTable: "languages",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_subject_translations_subjects_subject_id",
                        column: x => x.subject_id,
                        principalSchema: "academic",
                        principalTable: "subjects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "chapter_translations",
                schema: "academic",
                columns: table => new
                {
                    language_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    chapter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chapter_translations", x => new { x.chapter_id, x.language_code });
                    table.CheckConstraint("ck_chapter_translations_name", "name ~ '[^[:space:]]'");
                    table.ForeignKey(
                        name: "fk_chapter_translations_chapters_chapter_id",
                        column: x => x.chapter_id,
                        principalSchema: "academic",
                        principalTable: "chapters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_chapter_translations_languages_language_code",
                        column: x => x.language_code,
                        principalSchema: "platform",
                        principalTable: "languages",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "topics",
                schema: "academic",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    chapter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "Draft"),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    first_published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_topics", x => x.id);
                    table.CheckConstraint("ck_topics_deleted_never_published", "is_deleted = false OR (first_published_at IS NULL AND status <> 'Published')");
                    table.CheckConstraint("ck_topics_deleted_state", "(is_deleted = false AND deleted_at IS NULL AND deleted_by IS NULL) OR (is_deleted = true AND deleted_at IS NOT NULL)");
                    table.CheckConstraint("ck_topics_display_order", "display_order >= 1");
                    table.CheckConstraint("ck_topics_published", "status <> 'Published' OR (published_at IS NOT NULL AND first_published_at IS NOT NULL)");
                    table.CheckConstraint("ck_topics_status", "status IN ('Draft', 'Published', 'Archived')");
                    table.ForeignKey(
                        name: "fk_topics_chapters_chapter_id",
                        column: x => x.chapter_id,
                        principalSchema: "academic",
                        principalTable: "chapters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "subtopics",
                schema: "academic",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    topic_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    display_order = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "Draft"),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    first_published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_subtopics", x => x.id);
                    table.CheckConstraint("ck_subtopics_deleted_never_published", "is_deleted = false OR (first_published_at IS NULL AND status <> 'Published')");
                    table.CheckConstraint("ck_subtopics_deleted_state", "(is_deleted = false AND deleted_at IS NULL AND deleted_by IS NULL) OR (is_deleted = true AND deleted_at IS NOT NULL)");
                    table.CheckConstraint("ck_subtopics_display_order", "display_order >= 1");
                    table.CheckConstraint("ck_subtopics_published", "status <> 'Published' OR (published_at IS NOT NULL AND first_published_at IS NOT NULL)");
                    table.CheckConstraint("ck_subtopics_status", "status IN ('Draft', 'Published', 'Archived')");
                    table.ForeignKey(
                        name: "fk_subtopics_topics_topic_id",
                        column: x => x.topic_id,
                        principalSchema: "academic",
                        principalTable: "topics",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "topic_translations",
                schema: "academic",
                columns: table => new
                {
                    language_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    topic_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_topic_translations", x => new { x.topic_id, x.language_code });
                    table.CheckConstraint("ck_topic_translations_name", "name ~ '[^[:space:]]'");
                    table.ForeignKey(
                        name: "fk_topic_translations_languages_language_code",
                        column: x => x.language_code,
                        principalSchema: "platform",
                        principalTable: "languages",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_topic_translations_topics_topic_id",
                        column: x => x.topic_id,
                        principalSchema: "academic",
                        principalTable: "topics",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "subtopic_translations",
                schema: "academic",
                columns: table => new
                {
                    language_code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    subtopic_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_subtopic_translations", x => new { x.subtopic_id, x.language_code });
                    table.CheckConstraint("ck_subtopic_translations_name", "name ~ '[^[:space:]]'");
                    table.ForeignKey(
                        name: "fk_subtopic_translations_languages_language_code",
                        column: x => x.language_code,
                        principalSchema: "platform",
                        principalTable: "languages",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_subtopic_translations_subtopics_subtopic_id",
                        column: x => x.subtopic_id,
                        principalSchema: "academic",
                        principalTable: "subtopics",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                schema: "academic",
                table: "classes",
                columns: new[] { "id", "grade" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-7000-8000-000000001005"), (short)5 },
                    { new Guid("00000000-0000-7000-8000-000000001006"), (short)6 },
                    { new Guid("00000000-0000-7000-8000-000000001007"), (short)7 },
                    { new Guid("00000000-0000-7000-8000-000000001008"), (short)8 },
                    { new Guid("00000000-0000-7000-8000-000000001009"), (short)9 },
                    { new Guid("00000000-0000-7000-8000-000000001010"), (short)10 },
                    { new Guid("00000000-0000-7000-8000-000000001011"), (short)11 },
                    { new Guid("00000000-0000-7000-8000-000000001012"), (short)12 }
                });

            migrationBuilder.InsertData(
                schema: "academic",
                table: "curriculum_editions",
                columns: new[] { "id", "board", "code", "created_at", "created_by", "is_provisional", "label", "official_title", "official_year", "primary_language_code", "status", "stream", "updated_at", "updated_by" },
                values: new object[] { new Guid("00000000-0000-7000-8000-000000002001"), "NCTB", "NCTB-BN-INITIAL", new DateTimeOffset(new DateTime(2026, 11, 13, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, true, "NCTB Bangla Version — Initial Edition", null, null, "bn", "Active", "BanglaVersion", null, null });

            migrationBuilder.InsertData(
                schema: "identity",
                table: "permissions",
                columns: new[] { "id", "code", "description", "group", "is_delegable" },
                values: new object[,]
                {
                    { new Guid("00000000-0000-7000-8000-000000000109"), "academic.manage", "Manage the academic structure.", "academic", true },
                    { new Guid("00000000-0000-7000-8000-000000000110"), "academic.publish", "Publish and unpublish academic structure items.", "academic", true }
                });

            migrationBuilder.CreateIndex(
                name: "ix_chapter_translations_language_code",
                schema: "academic",
                table: "chapter_translations",
                column: "language_code");

            migrationBuilder.CreateIndex(
                name: "ix_chapters_subject_id_display_order",
                schema: "academic",
                table: "chapters",
                columns: new[] { "subject_id", "display_order" },
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ux_classes_grade",
                schema: "academic",
                table: "classes",
                column: "grade",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_curriculum_editions_primary_language_code",
                schema: "academic",
                table: "curriculum_editions",
                column: "primary_language_code");

            migrationBuilder.CreateIndex(
                name: "ux_curriculum_editions_code",
                schema: "academic",
                table: "curriculum_editions",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_subject_translations_language_code",
                schema: "academic",
                table: "subject_translations",
                column: "language_code");

            migrationBuilder.CreateIndex(
                name: "ix_subjects_class_id_edition_id_display_order",
                schema: "academic",
                table: "subjects",
                columns: new[] { "class_id", "edition_id", "display_order" },
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ux_subjects_edition_id_class_id_code",
                schema: "academic",
                table: "subjects",
                columns: new[] { "edition_id", "class_id", "code" },
                unique: true,
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_subtopic_translations_language_code",
                schema: "academic",
                table: "subtopic_translations",
                column: "language_code");

            migrationBuilder.CreateIndex(
                name: "ix_subtopics_topic_id_display_order",
                schema: "academic",
                table: "subtopics",
                columns: new[] { "topic_id", "display_order" },
                filter: "is_deleted = false");

            migrationBuilder.CreateIndex(
                name: "ix_topic_translations_language_code",
                schema: "academic",
                table: "topic_translations",
                column: "language_code");

            migrationBuilder.CreateIndex(
                name: "ix_topics_chapter_id_display_order",
                schema: "academic",
                table: "topics",
                columns: new[] { "chapter_id", "display_order" },
                filter: "is_deleted = false");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // L1-B §16: role mappings of the two academic permissions are removed first (the composite foreign key
            // from identity.role_permissions restricts deleting a granted permission). Down destroys academic data:
            // development only, never on a database with real content.
            migrationBuilder.Sql(
                "DELETE FROM identity.role_permissions WHERE permission_id IN " +
                "('00000000-0000-7000-8000-000000000109', '00000000-0000-7000-8000-000000000110');");

            migrationBuilder.DropTable(
                name: "chapter_translations",
                schema: "academic");

            migrationBuilder.DropTable(
                name: "subject_groups",
                schema: "academic");

            migrationBuilder.DropTable(
                name: "subject_translations",
                schema: "academic");

            migrationBuilder.DropTable(
                name: "subtopic_translations",
                schema: "academic");

            migrationBuilder.DropTable(
                name: "topic_translations",
                schema: "academic");

            migrationBuilder.DropTable(
                name: "subtopics",
                schema: "academic");

            migrationBuilder.DropTable(
                name: "topics",
                schema: "academic");

            migrationBuilder.DropTable(
                name: "chapters",
                schema: "academic");

            migrationBuilder.DropTable(
                name: "subjects",
                schema: "academic");

            migrationBuilder.DropTable(
                name: "classes",
                schema: "academic");

            migrationBuilder.DropTable(
                name: "curriculum_editions",
                schema: "academic");

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-000000000109"));

            migrationBuilder.DeleteData(
                schema: "identity",
                table: "permissions",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-7000-8000-000000000110"));

            migrationBuilder.Sql("DROP SCHEMA academic RESTRICT;");
        }
    }
}
