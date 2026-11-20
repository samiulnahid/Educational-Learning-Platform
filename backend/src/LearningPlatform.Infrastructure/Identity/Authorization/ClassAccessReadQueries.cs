using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Identity.Authorization;

/// <summary>
/// <see cref="IClassAccessReadQueries"/> with EF Core (S4.2): one SQL statement per read, never cached. The account
/// conditions are part of the statement (owner decision D2): not deleted, usable now (<c>Active</c>, or <c>Suspended</c>
/// with an ended suspension, as <see cref="AccountAccess"/>), the stated role, and for a Student a confirmed email.
/// Only stored classes are read: <c>user_class_access</c>, or the <b>Approved</b> <c>student_class_access</c> rows;
/// the declared and the primary class are never read.
/// </summary>
internal sealed class ClassAccessReadQueries(AppDbContext db, TimeProvider timeProvider) : IClassAccessReadQueries
{
    public async Task<ClassAccessAccount?> GetStaffAssignmentsAsync(Guid userId, Guid roleId, CancellationToken cancellationToken = default)
    {
        if (!UserClassAccess.IsAssignableRole(roleId))
        {
            return null;
        }

        var row = await EligibleUsers(timeProvider.GetUtcNow())
            .Where(user => user.Id == userId && user.RoleId == roleId)
            .Select(user => new
            {
                user.Status,
                user.SuspendedUntil,
                user.IsDeleted,
                user.EmailConfirmed,
                ClassIds = db.Set<UserClassAccess>()
                    .Where(access => access.UserId == user.Id && access.RoleId == user.RoleId)
                    .OrderBy(access => access.ClassId)
                    .Select(access => access.ClassId)
                    .ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        return row is null ? null : new ClassAccessAccount(row.Status, row.SuspendedUntil, row.IsDeleted, row.EmailConfirmed, row.ClassIds);
    }

    public async Task<ClassAccessAccount?> GetApprovedStudentAccessAsync(Guid studentUserId, CancellationToken cancellationToken = default)
    {
        var row = await EligibleUsers(timeProvider.GetUtcNow())
            .Where(user => user.Id == studentUserId && user.RoleId == SystemRoles.StudentId && user.EmailConfirmed)
            .Select(user => new
            {
                user.Status,
                user.SuspendedUntil,
                user.IsDeleted,
                user.EmailConfirmed,
                ClassIds = db.Set<StudentClassAccess>()
                    .Where(access => access.StudentUserId == user.Id && access.Status == StudentClassAccessStatus.Approved)
                    .OrderBy(access => access.ClassId)
                    .Select(access => access.ClassId)
                    .ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        return row is null ? null : new ClassAccessAccount(row.Status, row.SuspendedUntil, row.IsDeleted, row.EmailConfirmed, row.ClassIds);
    }

    /// <summary>Accounts that may use class access now: not deleted and allowed by <see cref="AccountAccess"/>.</summary>
    private IQueryable<ApplicationUser> EligibleUsers(DateTimeOffset now) => db.Users
        .AsNoTracking()
        .IgnoreQueryFilters()
        .Where(user => !user.IsDeleted
            && (user.Status == AccountStatus.Active
                || (user.Status == AccountStatus.Suspended && user.SuspendedUntil != null && user.SuspendedUntil <= now)));
}
