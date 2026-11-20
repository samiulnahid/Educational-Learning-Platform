using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Authorization;

/// <summary>
/// The real <see cref="IClassAccessService"/> (SZ-04, S4.2; security-zone §2e and §7). It replaces the development
/// implementation that gave every signed-in session every class (constraint 10).
/// <list type="bullet">
/// <item>Identity and role come from the database-checked profile of the request (<see cref="ICurrentUserProfile"/>,
/// built by the session check), never from token claims alone. No profile (anonymous, the Worker) gets no class.</item>
/// <item>SuperAdmin: every class, without a query. AcademicAdmin and Marketing: exactly their assignments. Student:
/// exactly its approved access, while active, not deleted and with a confirmed email. Any other role: no class.</item>
/// <item>The declared class and the primary class never grant anything; subscription entitlements are a separate check
/// (S4-D17); permissions are checked separately (constraint 7).</item>
/// <item>Read once per request and kept for that request only (S4-D9; scoped service, no cross-request or Redis cache),
/// so a change applies from the next request (S4-D8).</item>
/// </list>
/// </summary>
public sealed class ClassAccessService(
    ICurrentUserProfile currentUser,
    IClassAccessReadQueries reads,
    TimeProvider timeProvider) : IClassAccessService
{
    private ClassScope? _scope;

    public async Task<ClassScope> GetScopeAsync(CancellationToken cancellationToken = default) =>
        _scope ??= await LoadAsync(cancellationToken);

    public async Task<bool> CanAccessClassAsync(Guid classId, CancellationToken cancellationToken = default) =>
        (await GetScopeAsync(cancellationToken)).Contains(classId);

    private async Task<ClassScope> LoadAsync(CancellationToken cancellationToken)
    {
        var profile = currentUser.Profile;
        if (profile is null)
        {
            return ClassScope.None;
        }

        var basis = ClassScopeRules.BasisFor(profile.Role);
        var account = basis switch
        {
            ClassScopeBasis.StaffAssignments => await reads.GetStaffAssignmentsAsync(
                profile.UserId, SystemRoles.All.Single(role => role.Name == profile.Role).Id, cancellationToken),
            ClassScopeBasis.ApprovedStudentAccess => await reads.GetApprovedStudentAccessAsync(profile.UserId, cancellationToken),
            _ => null,
        };

        return ClassScopeRules.Resolve(basis, account, timeProvider.GetUtcNow());
    }
}
