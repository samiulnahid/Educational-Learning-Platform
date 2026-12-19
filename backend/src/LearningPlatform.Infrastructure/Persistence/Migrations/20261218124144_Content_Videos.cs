using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Content_Videos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_items_content_type",
                schema: "content",
                table: "items");

            migrationBuilder.CreateTable(
                name: "videos",
                schema: "content",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    class_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider_video_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    failure_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    max_bytes = table.Column<long>(type: "bigint", nullable: false),
                    max_duration_seconds = table.Column<int>(type: "integer", nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: true),
                    duration_seconds = table.Column<int>(type: "integer", nullable: true),
                    upload_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status_changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ready_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_videos", x => x.id);
                    table.CheckConstraint("ck_videos_failure", "(status IN ('Failed', 'Abandoned')) = (failure_code IS NOT NULL) AND (status = 'Abandoned') = (failure_code IS NOT DISTINCT FROM 'NotAttached')");
                    table.CheckConstraint("ck_videos_failure_code", "failure_code IS NULL OR failure_code IN ('ProviderError', 'TooLarge', 'TooLong', 'Missing', 'NotAttached')");
                    table.CheckConstraint("ck_videos_limits", "max_bytes > 0 AND max_duration_seconds > 0");
                    table.CheckConstraint("ck_videos_measures", "(size_bytes IS NULL OR size_bytes >= 0) AND (duration_seconds IS NULL OR duration_seconds >= 0)");
                    table.CheckConstraint("ck_videos_provider_video_id", "(provider_video_id IS NULL OR provider_video_id ~ '^[A-Za-z0-9_-]{1,100}$') AND (status <> 'Reserved' OR provider_video_id IS NULL) AND (status NOT IN ('AwaitingUpload', 'Processing', 'Ready', 'Failed') OR provider_video_id IS NOT NULL)");
                    table.CheckConstraint("ck_videos_ready", "(status = 'Ready') = (ready_at IS NOT NULL) AND (status <> 'Ready' OR (size_bytes IS NOT NULL AND size_bytes <= max_bytes AND duration_seconds IS NOT NULL AND duration_seconds <= max_duration_seconds))");
                    table.CheckConstraint("ck_videos_status", "status IN ('Reserved', 'AwaitingUpload', 'Processing', 'Ready', 'Failed', 'Abandoned')");
                    table.ForeignKey(
                        name: "fk_videos_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "content",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_videos_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_videos_versions_version_id",
                        column: x => x.version_id,
                        principalSchema: "content",
                        principalTable: "versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "version_videos",
                schema: "content",
                columns: table => new
                {
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    video_id = table.Column<Guid>(type: "uuid", nullable: false),
                    linked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_version_videos", x => x.version_id);
                    table.ForeignKey(
                        name: "fk_version_videos_versions_version_id",
                        column: x => x.version_id,
                        principalSchema: "content",
                        principalTable: "versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_version_videos_videos_video_id",
                        column: x => x.video_id,
                        principalSchema: "content",
                        principalTable: "videos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_items_content_type",
                schema: "content",
                table: "items",
                sql: "content_type IN ('TextNote', 'McqQuestion', 'CqQuestion', 'Video')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_items_video_anchor",
                schema: "content",
                table: "items",
                sql: "content_type <> 'Video' OR anchor_kind IN ('Topic', 'Subtopic')");

            migrationBuilder.CreateIndex(
                name: "ix_version_videos_video_id",
                schema: "content",
                table: "version_videos",
                column: "video_id");

            migrationBuilder.CreateIndex(
                name: "ix_videos_class_id_status",
                schema: "content",
                table: "videos",
                columns: new[] { "class_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_videos_created_by",
                schema: "content",
                table: "videos",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_videos_item_id",
                schema: "content",
                table: "videos",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "ix_videos_version_id_created_at",
                schema: "content",
                table: "videos",
                columns: new[] { "version_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ux_videos_provider_video_id",
                schema: "content",
                table: "videos",
                column: "provider_video_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_videos_version_id_reserved",
                schema: "content",
                table: "videos",
                column: "version_id",
                unique: true,
                filter: "status = 'Reserved'");

            migrationBuilder.Sql(ContentVideosSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ContentVideosSql.DownGuard);
            migrationBuilder.Sql(ContentVideosSql.Down);

            migrationBuilder.DropTable(
                name: "version_videos",
                schema: "content");

            migrationBuilder.DropTable(
                name: "videos",
                schema: "content");

            migrationBuilder.DropCheckConstraint(
                name: "ck_items_content_type",
                schema: "content",
                table: "items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_items_video_anchor",
                schema: "content",
                table: "items");

            migrationBuilder.AddCheckConstraint(
                name: "ck_items_content_type",
                schema: "content",
                table: "items",
                sql: "content_type IN ('TextNote', 'McqQuestion', 'CqQuestion')");
        }
    }
}
