using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Identity.Authorization;

namespace LearningPlatform.Infrastructure.Identity.Authorization;

/// <summary>
/// The development implementation of <see cref="IClassAccessService"/> (L1-B §11): an authenticated session sees every
/// class, otherwise none. It has no class assignment, subscription or demo logic and is not environment-specific: it is
/// the behavior until S4 replaces this registration. Permissions are checked separately (<c>RequirePermission</c>).
/// </summary>
internal sealed class UnscopedClassAccessService(ICurrentUser currentUser) : IClassAccessService
{
    public Task<ClassScope> GetScopeAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(currentUser.IsAuthenticated ? ClassScope.All : ClassScope.None);

    public Task<bool> CanAccessClassAsync(Guid classId, CancellationToken cancellationToken = default) =>
        Task.FromResult(currentUser.IsAuthenticated);
}
