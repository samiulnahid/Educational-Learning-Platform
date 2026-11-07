using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Infrastructure.Identity;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Persistence;

/// <summary>
/// The single EF Core context for the modular monolith. Each module maps its tables into its own
/// PostgreSQL schema through <see cref="IEntityTypeConfiguration{TEntity}"/> classes under
/// <c>Persistence/Configurations/&lt;Module&gt;</c>.
/// <para>
/// It derives from <see cref="IdentityUserContext{TUser, TKey}"/>, not <c>IdentityDbContext</c>: only
/// Identity's user, claim, login and token tables are mapped, never its role tables. Roles and
/// permissions are the platform's own tables, so there is exactly one role system
/// (security-zone §4). It also stores the shared Data Protection key ring (decision D7).
/// </para>
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityUserContext<ApplicationUser, Guid>(options), IAppDbContext, IDataProtectionKeyContext
{
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    /// <summary>
    /// Fixed explicitly, so the schema never depends on how Identity's options are configured.
    /// Version 3 would add a passkey table, which is out of scope.
    /// </summary>
    protected override Version SchemaVersion => IdentitySchemaVersions.Version2;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Identity's base mapping first: the configurations below rename its tables into the
        // identity schema and replace its indexes.
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
