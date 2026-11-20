namespace LearningPlatform.Application.Identity.Authorization;

/// <summary>
/// The purpose-built reads of the class-scope decision (S4.2; decision I3: no generic repository, no EF in
/// Application). Each is one SQL statement and returns <c>null</c> when the account is not eligible: the query itself
/// requires the account to be usable now (active, or a suspension that has ended), not deleted, and to hold the stated
/// role; the Student read also requires a confirmed email (S4-D16, owner decision D2). Never cached.
/// </summary>
public interface IClassAccessReadQueries
{
    /// <summary>The <c>user_class_access</c> classes of an AcademicAdmin or Marketing account that holds <paramref name="roleId"/>.</summary>
    Task<ClassAccessAccount?> GetStaffAssignmentsAsync(Guid userId, Guid roleId, CancellationToken cancellationToken = default);

    /// <summary>The <b>approved</b> (not revoked) <c>student_class_access</c> classes of a Student account.</summary>
    Task<ClassAccessAccount?> GetApprovedStudentAccessAsync(Guid studentUserId, CancellationToken cancellationToken = default);
}
