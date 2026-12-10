using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Content_AssetObjects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // OB-61 object tracking: the table is deliberately outside the EF Core model (no entity, no DbSet); it is
            // reached only through the SECURITY DEFINER functions created here (see ContentAssetObjectsSql).
            migrationBuilder.Sql(ContentAssetObjectsSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ContentAssetObjectsSql.Down);
        }
    }
}
