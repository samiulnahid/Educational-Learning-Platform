using LearningPlatform.Application.Common.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Persistence;

/// <summary>
/// <see cref="ITransactionRunner"/> over <see cref="AppDbContext"/>: one database transaction, run
/// through the provider's execution strategy. Pending changes are saved before the commit. On
/// failure nothing is committed and the tracked changes are discarded, so they cannot be saved later
/// by accident.
/// </summary>
internal sealed class TransactionRunner(AppDbContext db) : ITransactionRunner
{
    public async Task<TResult> ExecuteAsync<TResult>(
        Func<CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        if (db.Database.CurrentTransaction is not null)
        {
            // Nested call: the outer runner saves and commits.
            return await operation(cancellationToken);
        }

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(
            async token =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(token);
                try
                {
                    var result = await operation(token);
                    await db.SaveChangesAsync(token);
                    await transaction.CommitAsync(token);
                    return result;
                }
                catch
                {
                    db.ChangeTracker.Clear();
                    throw;
                }
            },
            cancellationToken);
    }

    public async Task<TResult> ExecuteWithOutcomeAsync<TResult>(
        Func<CancellationToken, Task<TransactionOutcome<TResult>>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        if (db.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                "A transaction with an explicit outcome cannot run inside another transaction: a partial rollback is not possible.");
        }

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(
            async token =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(token);
                try
                {
                    var outcome = await operation(token);
                    if (outcome.ShouldCommit)
                    {
                        await db.SaveChangesAsync(token);
                        await transaction.CommitAsync(token);
                    }
                    else
                    {
                        // Explicit rollback: statements already executed are undone, staged changes are dropped.
                        db.ChangeTracker.Clear();
                        await transaction.RollbackAsync(token);
                    }

                    return outcome.Value;
                }
                catch
                {
                    db.ChangeTracker.Clear();
                    throw;
                }
            },
            cancellationToken);
    }

    public Task ExecuteAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        return ExecuteAsync(
            async token =>
            {
                await operation(token);
                return true;
            },
            cancellationToken);
    }
}
