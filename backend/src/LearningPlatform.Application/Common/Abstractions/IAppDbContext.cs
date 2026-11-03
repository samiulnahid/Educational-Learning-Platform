namespace LearningPlatform.Application.Common.Abstractions;

/// <summary>
/// Unit of work over the application database. Module <c>DbSet</c>s are added here as modules are built.
/// </summary>
public interface IAppDbContext
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
