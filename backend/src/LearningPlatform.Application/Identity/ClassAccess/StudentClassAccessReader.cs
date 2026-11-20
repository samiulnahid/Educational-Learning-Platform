using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.ClassAccess;

/// <summary>
/// The Student fields of <c>GET /me</c>, sign-in and the second sign-in step (S4-D13R, owner decision D-C). Only for
/// Students, with one SQL statement; every other role gets <c>null</c> without a query. The approved classes are the
/// <b>effective</b> ones: the stored approved classes pass through the class-scope rules (<see cref="ClassScopeRules"/>,
/// the same rules as <see cref="IClassAccessService"/>), so <c>/me</c> never shows access the Student does not have (an
/// inactive, deleted or unverified account shows none). It is keyed by the user id, not by the request's profile,
/// because sign-in answers before a session profile exists. The declared class is shown as it is and never grants
/// anything; the primary class is shown only when it is one of the effective approved classes.
/// </summary>
public sealed class StudentClassAccessReader(IClassAccessManagementReadQueries reads, TimeProvider timeProvider)
{
    public async Task<MeStudentClassAccessResponse?> GetAsync(Guid userId, string role, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(role, SystemRoles.Student, StringComparison.Ordinal))
        {
            return null;
        }

        var classes = await reads.GetStudentClassesAsync(userId, cancellationToken);
        var scope = ClassScopeRules.Resolve(ClassScopeBasis.ApprovedStudentAccess, classes?.Account, timeProvider.GetUtcNow());
        var approved = ClassAccessManagement.InGradeOrder(scope.ClassIds);
        var primary = classes?.PrimaryClassId is { } primaryClassId && approved.Contains(primaryClassId) ? primaryClassId : (Guid?)null;
        return new MeStudentClassAccessResponse(classes?.DeclaredClassId, approved, primary);
    }
}
