namespace LearningPlatform.Application.Common.Abstractions;

/// <summary>
/// Unit of work over the application database: saves the changes made through the modules'
/// purpose-built repository interfaces. It never exposes <c>DbSet</c>s or <c>IQueryable</c>; modules
/// define their own persistence interfaces, implemented in Infrastructure (Decision I3). Atomic
/// multi-write operations use <see cref="ITransactionRunner"/>.
/// </summary>
public interface IAppDbContext
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
