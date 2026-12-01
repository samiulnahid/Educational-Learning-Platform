using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Identity.Users;

/// <summary>
/// <see cref="IAccountRowLock"/> over <c>identity.users</c>: one parameterised <c>SELECT … FOR UPDATE</c> of a
/// non-deleted account in the caller's transaction. The transaction check comes first, so outside
/// <c>ITransactionRunner</c> no statement is ever started.
/// </summary>
internal sealed class AccountRowLock(AppDbContext db) : IAccountRowLock
{
    public async Task<bool> LockExistingAccountAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The account row lock must run inside ITransactionRunner.");
        }

        var locked = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM identity.users WHERE id = {userId} AND is_deleted = false FOR UPDATE")
            .ToListAsync(cancellationToken);
        return locked.Count == 1;
    }
}
