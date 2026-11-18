namespace LearningPlatform.Application.Identity.Authorization;

/// <summary>
/// Class scope of the signed-in user (security-zone D4, SZ-04). The contract belongs to Security; other modules only
/// call it, with class ids read from the database, never from the client. A class outside the scope is answered as
/// not found (404). L1 registers a development implementation (every authenticated session sees every class); S4
/// replaces it with assignment-based scope, and P3 adds subscriptions. Decisions are never cached.
/// </summary>
public interface IClassAccessService
{
    Task<ClassScope> GetScopeAsync(CancellationToken cancellationToken = default);

    Task<bool> CanAccessClassAsync(Guid classId, CancellationToken cancellationToken = default);
}

/// <summary>Either every class, or exactly <see cref="ClassIds"/>.</summary>
public sealed record ClassScope(bool AllClasses, IReadOnlySet<Guid> ClassIds)
{
    public static ClassScope All { get; } = new(true, new HashSet<Guid>());

    public static ClassScope None { get; } = new(false, new HashSet<Guid>());

    public bool Contains(Guid classId) => AllClasses || ClassIds.Contains(classId);
}
