using LearningPlatform.Application.Identity.ClassAccess;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Identity.Authorization;

/// <summary>
/// EF Core implementation of <see cref="IClassAccessRepository"/> (S4.3). Changes are only staged; they are saved with
/// the audit event when the <c>ITransactionRunner</c> transaction commits.
/// </summary>
internal sealed class ClassAccessRepository(AppDbContext db) : IClassAccessRepository
{
    public async Task<ClassAccessTarget?> LockTargetAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();

        // The target's user row is the lock of its class set (S4-D10), the same row and lock order as user management
        // (status changes, session revocation): concurrent changes of one account run one after another.
        var locked = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM identity.users WHERE id = {userId} AND is_deleted = false FOR UPDATE")
            .ToListAsync(cancellationToken);
        if (locked.Count != 1)
        {
            return null;
        }

        // The role and the account state as stored, read under the lock; never taken from the request.
        var account = await db.Users
            .AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => new { user.RoleId, user.Status, user.SuspendedUntil, user.EmailConfirmed })
            .SingleAsync(cancellationToken);
        return new ClassAccessTarget(userId, account.RoleId, account.Status, account.SuspendedUntil, account.EmailConfirmed);
    }

    public async Task<IReadOnlyList<UserClassAccess>> GetStaffAssignmentsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        return await db.Set<UserClassAccess>().Where(access => access.UserId == userId).ToListAsync(cancellationToken);
    }

    public void AddStaffAssignment(UserClassAccess assignment)
    {
        RequireTransaction();
        db.Set<UserClassAccess>().Add(assignment);
    }

    public void RemoveStaffAssignment(UserClassAccess assignment)
    {
        RequireTransaction();
        db.Set<UserClassAccess>().Remove(assignment);
    }

    public async Task<IReadOnlyList<StudentClassAccess>> GetStudentAccessAsync(Guid studentUserId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        return await db.Set<StudentClassAccess>().Where(access => access.StudentUserId == studentUserId).ToListAsync(cancellationToken);
    }

    public async Task<StudentProfile?> GetStudentProfileAsync(Guid studentUserId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        return await db.Set<StudentProfile>().SingleOrDefaultAsync(profile => profile.UserId == studentUserId, cancellationToken);
    }

    public void AddStudentAccess(StudentClassAccess access)
    {
        RequireTransaction();
        db.Set<StudentClassAccess>().Add(access);
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Class access changes must run inside ITransactionRunner.");
        }
    }
}
