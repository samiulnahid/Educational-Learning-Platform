using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Identity.ClassAccess;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Identity.Authorization;

/// <summary><see cref="IClassAccessManagementReadQueries"/> with no-tracking, projected EF Core queries (S4.3); never cached.</summary>
internal sealed class ClassAccessManagementReadQueries(AppDbContext db) : IClassAccessManagementReadQueries
{
    public async Task<StoredClassAccess?> GetStoredAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var account = await db.Users
            .AsNoTracking()
            .Where(user => user.Id == userId && !user.IsDeleted)
            .Select(user => new
            {
                user.RoleId,
                user.Status,
                user.SuspendedUntil,
                user.EmailConfirmed,
                DeclaredClassId = db.Set<StudentProfile>().Where(profile => profile.UserId == user.Id).Select(profile => profile.DeclaredClassId).FirstOrDefault(),
                PrimaryClassId = db.Set<StudentProfile>().Where(profile => profile.UserId == user.Id).Select(profile => profile.PrimaryClassId).FirstOrDefault(),
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (account is null)
        {
            return null;
        }

        IReadOnlyList<Guid> classIds = account.RoleId == SystemRoles.StudentId
            ? await db.Set<StudentClassAccess>()
                .AsNoTracking()
                .Where(access => access.StudentUserId == userId && access.Status == StudentClassAccessStatus.Approved)
                .Select(access => access.ClassId)
                .ToListAsync(cancellationToken)
            : UserClassAccess.IsAssignableRole(account.RoleId)
                ? await db.Set<UserClassAccess>()
                    .AsNoTracking()
                    .Where(access => access.UserId == userId)
                    .Select(access => access.ClassId)
                    .ToListAsync(cancellationToken)
                : [];
        return new StoredClassAccess(
            account.RoleId,
            new ClassAccessAccount(account.Status, account.SuspendedUntil, IsDeleted: false, account.EmailConfirmed, classIds),
            account.DeclaredClassId,
            account.PrimaryClassId);
    }

    public async Task<StudentClasses?> GetStudentClassesAsync(Guid studentUserId, CancellationToken cancellationToken = default)
    {
        var row = await db.Users
            .AsNoTracking()
            .Where(user => user.Id == studentUserId && user.RoleId == SystemRoles.StudentId)
            .Select(user => new
            {
                user.Status,
                user.SuspendedUntil,
                user.IsDeleted,
                user.EmailConfirmed,
                ClassIds = db.Set<StudentClassAccess>()
                    .Where(access => access.StudentUserId == user.Id && access.Status == StudentClassAccessStatus.Approved)
                    .Select(access => access.ClassId)
                    .ToList(),
                DeclaredClassId = db.Set<StudentProfile>().Where(profile => profile.UserId == user.Id).Select(profile => profile.DeclaredClassId).FirstOrDefault(),
                PrimaryClassId = db.Set<StudentProfile>().Where(profile => profile.UserId == user.Id).Select(profile => profile.PrimaryClassId).FirstOrDefault(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        return row is null
            ? null
            : new StudentClasses(
                new ClassAccessAccount(row.Status, row.SuspendedUntil, row.IsDeleted, row.EmailConfirmed, row.ClassIds),
                row.DeclaredClassId,
                row.PrimaryClassId);
    }
}
