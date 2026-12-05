using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Content_Assets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "version_assets",
                schema: "content",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    file_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<byte[]>(type: "bytea", nullable: false),
                    storage_key = table.Column<string>(type: "character varying(47)", maxLength: 47, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_version_assets", x => x.id);
                    table.CheckConstraint("ck_version_assets_file_name", "file_name ~ '[^[:space:]]' AND file_name !~ '[/\\\\[:cntrl:]]'");
                    table.CheckConstraint("ck_version_assets_kind", "kind IN ('Pdf', 'Png', 'Jpeg', 'Webp')");
                    table.CheckConstraint("ck_version_assets_sha256", "octet_length(sha256) = 32");
                    table.CheckConstraint("ck_version_assets_size_bytes", "size_bytes BETWEEN 1 AND 26214400");
                    table.CheckConstraint("ck_version_assets_storage_key", "storage_key ~ '^content-assets/[0-9a-f]{32}$'");
                    table.ForeignKey(
                        name: "fk_version_assets_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_version_assets_versions_version_id",
                        column: x => x.version_id,
                        principalSchema: "content",
                        principalTable: "versions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_version_assets_created_by",
                schema: "content",
                table: "version_assets",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_version_assets_version_id_created_at",
                schema: "content",
                table: "version_assets",
                columns: new[] { "version_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ux_version_assets_storage_key",
                schema: "content",
                table: "version_assets",
                column: "storage_key",
                unique: true);

            // Draft-only changes and immutable rows (see ContentAssetsSql).
            migrationBuilder.Sql(ContentAssetsSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ContentAssetsSql.Down);

            migrationBuilder.DropTable(
                name: "version_assets",
                schema: "content");
        }
    }
}
