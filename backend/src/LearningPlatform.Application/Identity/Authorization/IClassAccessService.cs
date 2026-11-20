namespace LearningPlatform.Application.Identity.Authorization;

/// <summary>
/// Class scope of the signed-in user (security-zone D4, SZ-04). The contract belongs to Security; other modules only
/// call it, with class ids read from the database, never from the client. A class outside the scope is answered as
/// not found (404). The implementation is <see cref="ClassAccessService"/> (S4.2): SuperAdmin every class, staff their
/// assignments, Students their approved access; subscription entitlements are a separate check (P3). The scope is read
/// at most once per request and kept for the current request only; it is never cached across requests.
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
