using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.ClassAccess;

/// <summary>The target account of a class-access change, as read under its row lock (S4.3; S4.4 adds its state).</summary>
/// <param name="UserId">The account.</param>
/// <param name="RoleId">The account's role from the database, never from the request.</param>
/// <param name="Status">The stored status, for the effective classes of the response (S4.4, D-2).</param>
/// <param name="SuspendedUntil">When a suspension ends, if set.</param>
/// <param name="EmailConfirmed">Whether the email address is confirmed.</param>
public sealed record ClassAccessTarget(Guid UserId, Guid RoleId, AccountStatus Status, DateTimeOffset? SuspendedUntil, bool EmailConfirmed);

/// <summary>
/// The writes of class-access management (S4.3; decision I3: purpose-built, no EF in Application). Implemented in
/// Infrastructure with EF Core. Every method must run inside <c>ITransactionRunner</c>; the staged changes are saved with
/// the audit event when the transaction commits. The database accepts only AcademicAdmin and Marketing rows in
/// <c>user_class_access</c> and only Student rows in <c>student_class_access</c> (S4-D7), whatever the caller does.
/// </summary>
public interface IClassAccessRepository
{
    /// <summary>
    /// Locks the target user's row (<c>SELECT … FOR UPDATE</c>) until the transaction ends, so concurrent changes of one
    /// account's class access (and its status changes) run one after another (S4-D10). Returns the account and its stored
    /// role, or <c>null</c> when it does not exist or is deleted.
    /// </summary>
    Task<ClassAccessTarget?> LockTargetAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>The stored assignments of an AcademicAdmin or Marketing account (tracked; read after the lock).</summary>
    Task<IReadOnlyList<UserClassAccess>> GetStaffAssignmentsAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Stages a new assignment.</summary>
    void AddStaffAssignment(UserClassAccess assignment);

    /// <summary>Stages the removal of a stored assignment (S4-D10: a revocation removes the row).</summary>
    void RemoveStaffAssignment(UserClassAccess assignment);

    /// <summary>Every <c>student_class_access</c> row of a Student, approved or revoked (tracked; read after the lock).</summary>
    Task<IReadOnlyList<StudentClassAccess>> GetStudentAccessAsync(Guid studentUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The Student's profile (tracked), so a revocation can clear its primary class and the response can show the declared and
    /// primary class; <c>null</c> without one.
    /// </summary>
    Task<StudentProfile?> GetStudentProfileAsync(Guid studentUserId, CancellationToken cancellationToken = default);

    /// <summary>Stages a new approval row.</summary>
    void AddStudentAccess(StudentClassAccess access);
}

/// <summary>An account's stored class access for <c>GET /users/{id}/class-access</c>.</summary>
/// <param name="RoleId">The account's role.</param>
/// <param name="Account">
/// The account's state as stored and its stored classes (the staff assignments, or the Student's approved classes; empty for
/// any other role), for the effective classes (S4.4, D-2).
/// </param>
/// <param name="DeclaredClassId">A Student profile's declared class, or <c>null</c>.</param>
/// <param name="PrimaryClassId">A Student profile's primary class, or <c>null</c>.</param>
public sealed record StoredClassAccess(Guid RoleId, ClassAccessAccount Account, Guid? DeclaredClassId, Guid? PrimaryClassId);

/// <summary>
/// A Student's account state, stored approved classes and profile classes, for the <c>/me</c> fields (S4.3). The account
/// state is returned as stored; whether the classes apply is decided by <see cref="ClassScopeRules"/>.
/// </summary>
/// <param name="Account">Status, suspension end, deletion, email confirmation and the <b>Approved</b> classes.</param>
/// <param name="DeclaredClassId">The profile's declared class, or <c>null</c> (also without a profile).</param>
/// <param name="PrimaryClassId">The profile's primary class, or <c>null</c> (also without a profile).</param>
public sealed record StudentClasses(ClassAccessAccount Account, Guid? DeclaredClassId, Guid? PrimaryClassId);

/// <summary>
/// Read-only queries of class-access management and of the Student fields in <c>/me</c> (S4.3). No-tracking, projected
/// EF Core queries; nothing is cached.
/// </summary>
public interface IClassAccessManagementReadQueries
{
    /// <summary>The stored class access of a non-deleted account; <c>null</c> when it does not exist or is deleted.</summary>
    Task<StoredClassAccess?> GetStoredAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// One SQL statement: the Student account's state, its approved classes and its profile's declared and primary class;
    /// <c>null</c> when no Student account has this id.
    /// </summary>
    Task<StudentClasses?> GetStudentClassesAsync(Guid studentUserId, CancellationToken cancellationToken = default);
}
