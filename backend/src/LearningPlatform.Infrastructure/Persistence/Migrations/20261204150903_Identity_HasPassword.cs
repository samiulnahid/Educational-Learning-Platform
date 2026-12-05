using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LearningPlatform.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// G1-6a (backend-architecture.md §8.1.14): <c>identity.users.has_password</c>, a stored column PostgreSQL generates
    /// from <c>password_hash</c> (<c>password_hash IS NOT NULL AND password_hash &lt;&gt; ''</c>). It cannot be written
    /// directly, and it lets the Worker's dispatch-time eligibility check know whether an account has a password without
    /// any access to the hash column. Adding a stored generated column rewrites <c>identity.users</c> under an exclusive
    /// lock for the duration of the migration.
    /// </summary>
    public partial class Identity_HasPassword : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "has_password",
                schema: "identity",
                table: "users",
                type: "boolean",
                nullable: false,
                computedColumnSql: "password_hash IS NOT NULL AND password_hash <> ''",
                stored: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "has_password",
                schema: "identity",
                table: "users");
        }
    }
}
