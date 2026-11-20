using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Authorization;

/// <summary>Where a role's class scope comes from (SZ-04, security-zone §2e and §7; S4.2).</summary>
public enum ClassScopeBasis
{
    /// <summary>No class: anonymous, no profile, the Worker, an unknown role (constraint 8, fail closed).</summary>
    None,

    /// <summary>SuperAdmin: every class, without stored rows (constraint 4).</summary>
    AllClasses,

    /// <summary>AcademicAdmin and Marketing: exactly their <c>user_class_access</c> classes (constraint 5, S4-D4).</summary>
    StaffAssignments,

    /// <summary>Student: exactly its approved <c>student_class_access</c> classes (S4-D16, constraint 6R).</summary>
    ApprovedStudentAccess,
}

/// <summary>
/// The account state and classes read for one class-scope decision (<see cref="IClassAccessReadQueries"/>).
/// <paramref name="ClassIds"/> are the stored classes only (assignments, or approved Student access); the declared
/// class and the primary class are never part of it.
/// </summary>
public sealed record ClassAccessAccount(
    AccountStatus Status,
    DateTimeOffset? SuspendedUntil,
    bool IsDeleted,
    bool EmailConfirmed,
    IReadOnlyList<Guid> ClassIds);

/// <summary>
/// The class-scope decision as pure rules (S4.2), so every role and state can be tested without a database. The
/// subscription entitlement is never part of it (S4-D17); permissions are checked separately (constraint 7).
/// </summary>
public static class ClassScopeRules
{
    /// <summary>The basis for a role name from the database-checked profile; anything else gets none.</summary>
    public static ClassScopeBasis BasisFor(string? role) => role switch
    {
        SystemRoles.SuperAdmin => ClassScopeBasis.AllClasses,
        SystemRoles.AcademicAdmin or SystemRoles.Marketing => ClassScopeBasis.StaffAssignments,
        SystemRoles.Student => ClassScopeBasis.ApprovedStudentAccess,
        _ => ClassScopeBasis.None,
    };

    /// <summary>
    /// The scope for <paramref name="basis"/> and the account read for it. An account that is missing, deleted or not
    /// usable now (<see cref="AccountAccess"/>: suspended, blocked, disabled) gets no class, whatever it has stored
    /// (S4-D11); a Student also needs a confirmed email (S4-D16). The read query applies the same conditions in SQL;
    /// this is the second, independent check.
    /// </summary>
    public static ClassScope Resolve(ClassScopeBasis basis, ClassAccessAccount? account, DateTimeOffset now)
    {
        if (basis == ClassScopeBasis.AllClasses)
        {
            return ClassScope.All;
        }

        if (basis == ClassScopeBasis.None
            || account is null
            || account.IsDeleted
            || !AccountAccess.IsAllowed(account.Status, account.SuspendedUntil, now)
            || (basis == ClassScopeBasis.ApprovedStudentAccess && !account.EmailConfirmed))
        {
            return ClassScope.None;
        }

        return account.ClassIds.Count == 0 ? ClassScope.None : new ClassScope(false, account.ClassIds.ToHashSet());
    }
}
