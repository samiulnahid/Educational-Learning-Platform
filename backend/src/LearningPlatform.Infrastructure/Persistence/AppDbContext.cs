using LearningPlatform.Application.Common.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Persistence;

/// <summary>
/// The single EF Core context for the modular monolith. Each module maps its tables into its own
/// PostgreSQL schema through <see cref="IEntityTypeConfiguration{TEntity}"/> classes under
/// <c>Persistence/Configurations/&lt;Module&gt;</c>.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IAppDbContext
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
