using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Persistence;

/// <summary>
/// M1 (decision D2): the serialization locks on rows the API never updates (a role, a class). A row lock
/// (<c>SELECT … FOR UPDATE / NO KEY UPDATE</c>) needs UPDATE privilege on the locked table, which the least-privilege API
/// role must not have on <c>identity.roles</c> or <c>academic.classes</c>. A transaction-scoped advisory lock gives the
/// same serialization with no table privilege:
/// <list type="bullet">
/// <item>it is held until the transaction commits or rolls back (<c>pg_advisory_xact_lock</c>), and it is taken only
/// inside an open transaction (checked here), so a lock can never outlive, or be released before, the work it
/// protects;</item>
/// <item>two lockers of the same resource serialize; different resources never block each other;</item>
/// <item>it does not conflict with the KEY SHARE locks that foreign-key checks take on the referenced row, so inserting a
/// row that references the class or role is never held up (the former <c>FOR NO KEY UPDATE</c> on the class had the same
/// property).</item>
/// </list>
/// The key is <c>hashtextextended('&lt;scope&gt;:&lt;id&gt;', 0)</c>, the same 64-bit keyspace and form as the existing
/// <c>identity.users.email:</c> lock. The scope is a fixed literal in the statement text (never data); the id is a
/// parameter (its canonical lower-case text). Each scope is a distinct prefix, so locks of different resource types never
/// share a key. Every caller derives the key here, so all paths that must serialize use the same key.
/// </summary>
internal static class AdvisoryLocks
{
    /// <summary>The scope of the role locks (one per role id).</summary>
    public const string RoleScope = "identity.roles";

    /// <summary>The scope of the class locks (one per class id: a class's whole academic structure and its content).</summary>
    public const string ClassScope = "academic.classes";

    /// <summary>
    /// The scope of the test-start locks (one per test and Student: L6.1 starts of the same Student on the same test
    /// serialize, so the second sees the first's attempt instead of racing it to the attempt-number check).
    /// </summary>
    public const string TestStartScope = "assessment.test_attempts.start";

    /// <summary>
    /// L9a: the scope of the Student-tools locks (one per Student: their bookmark and note writes serialize, so the
    /// per-Student limits hold under concurrency; the database triggers take the same lock).
    /// </summary>
    public const string StudentToolsScope = "student_tools.student";

    /// <summary>Waits for, then holds until the transaction ends, the lock of <paramref name="roleId"/>.</summary>
    public static Task LockRoleAsync(AppDbContext db, Guid roleId, CancellationToken cancellationToken) =>
        LockAsync(db, RoleScope, roleId, cancellationToken);

    /// <summary>Waits for, then holds until the transaction ends, the lock of <paramref name="classId"/>.</summary>
    public static Task LockClassAsync(AppDbContext db, Guid classId, CancellationToken cancellationToken) =>
        LockAsync(db, ClassScope, classId, cancellationToken);

    /// <summary>Waits for, then holds until the transaction ends, the Student-tools lock of <paramref name="studentId"/>.</summary>
    public static Task LockStudentToolsAsync(AppDbContext db, Guid studentId, CancellationToken cancellationToken) =>
        LockAsync(db, StudentToolsScope, studentId, cancellationToken);

    /// <summary>Waits for, then holds until the transaction ends, the start lock of <paramref name="studentId"/> on <paramref name="testId"/>.</summary>
    public static async Task LockTestStartAsync(AppDbContext db, Guid testId, Guid studentId, CancellationToken cancellationToken)
    {
        RequireTransaction(db, TestStartScope);
        var statement = FormattableStringFactory.Create(
            "SELECT pg_advisory_xact_lock(hashtextextended('" + TestStartScope + ":' || {0}::text || ':' || {1}::text, 0))", testId, studentId);
        await db.Database.ExecuteSqlAsync(statement, cancellationToken);
    }

    private static async Task LockAsync(AppDbContext db, string scope, Guid id, CancellationToken cancellationToken)
    {
        RequireTransaction(db, scope);

        // Only the constant scope is composed into the statement text; the id is a parameter.
        var statement = FormattableStringFactory.Create(
            "SELECT pg_advisory_xact_lock(hashtextextended('" + scope + ":' || {0}::text, 0))", id);
        await db.Database.ExecuteSqlAsync(statement, cancellationToken);
    }

    private static void RequireTransaction(AppDbContext db, string scope)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException($"The {scope} lock must be taken inside ITransactionRunner, so it lasts until the commit.");
        }
    }
}
