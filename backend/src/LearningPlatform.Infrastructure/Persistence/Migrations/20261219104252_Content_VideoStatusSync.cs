using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Content_VideoStatusSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // L3.2a B2: the Worker's video status checks. The table is deliberately outside the EF Core model (no
            // entity, no DbSet); it is reached only through the SECURITY DEFINER functions created here (see
            // ContentVideoStatusSyncSql). The partial index on content.videos is SQL-only too, so the model is unchanged.
            migrationBuilder.Sql(ContentVideoStatusSyncSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The check rows are scheduling state only (claims and due times); dropping them loses no content.
            migrationBuilder.Sql(ContentVideoStatusSyncSql.Down);
        }
    }
}
