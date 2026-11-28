namespace LearningPlatform.Application.Platform.CacheGenerations;

/// <summary>
/// Durable cache generation tokens (C.1b), owned by Platform and stored in <c>platform.settings</c>. A token is a random
/// GUID; a cache includes it in its keys, so replacing the token makes every entry written under an older token
/// unreachable. PostgreSQL, not the cache, is the source of the token, so an invalidation can never be lost to a cache
/// outage.
/// </summary>
public interface ICacheGenerationStore
{
    /// <summary>
    /// The current token, read from the database on every call (never kept in memory between calls). A missing or
    /// unreadable token is created first; concurrent callers all end up with the same committed token.
    /// </summary>
    Task<Guid> GetAsync(CacheGeneration generation, CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces the token with a new random one. Inside the caller's transaction it commits or rolls back together with
    /// the caller's data change; outside a transaction (API startup) it is one atomic statement.
    /// </summary>
    Task RotateAsync(CacheGeneration generation, CancellationToken cancellationToken = default);
}

/// <summary>The caches that have a generation token.</summary>
public enum CacheGeneration
{
    /// <summary>Student academic browsing (C.1b), key <c>academic.student_cache_generation</c>.</summary>
    StudentAcademic,
}
