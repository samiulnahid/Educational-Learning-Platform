namespace LearningPlatform.Contracts.Identity;

/// <summary>
/// The complete new class set of an account (S4.3, <c>PUT /api/v1/users/{id}/class-access</c>): the class assignments
/// of an AcademicAdmin or Marketing account, or the approved class access of a Student.
/// </summary>
/// <param name="ClassIds">Canonical class ids, without duplicates; an empty list removes every class.</param>
public sealed record ReplaceClassAccessRequest(IReadOnlyList<Guid>? ClassIds);

/// <summary>An account's stored class access (S4.3, SZ-04).</summary>
/// <param name="UserId">The account.</param>
/// <param name="Role">The account's role: <c>AcademicAdmin</c>, <c>Marketing</c> or <c>Student</c>.</param>
/// <param name="ClassIds">
/// The stored classes in grade order: the assignments of an AcademicAdmin or Marketing account, or the approved (not
/// revoked) classes of a Student. Stored access is necessary but not sufficient: the account must also be usable (active,
/// not deleted; a Student also needs a confirmed email) before it gives any class scope.
/// </param>
public sealed record UserClassAccessResponse(Guid UserId, string Role, IReadOnlyList<Guid> ClassIds);

/// <summary>
/// A Student's classes in <c>/me</c> (S4-D13R, owner decision D-C). Only for Students; every other role gets <c>null</c>.
/// </summary>
/// <param name="DeclaredClassId">The class the Student declared, or <c>null</c>. Descriptive only: it never grants access.</param>
/// <param name="ApprovedClassIds">
/// The classes the Student can use now, in grade order: its approved class access, and only while the account is
/// active, not deleted and has a confirmed email (the same rule as the class scope); otherwise empty.
/// </param>
/// <param name="PrimaryClassId">The primary class, when it is one of <paramref name="ApprovedClassIds"/>; otherwise <c>null</c>.</param>
public sealed record MeStudentClassAccessResponse(Guid? DeclaredClassId, IReadOnlyList<Guid> ApprovedClassIds, Guid? PrimaryClassId);
