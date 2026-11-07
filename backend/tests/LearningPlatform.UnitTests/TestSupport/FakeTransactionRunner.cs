using LearningPlatform.Application.Common.Abstractions;

namespace LearningPlatform.UnitTests.TestSupport;

/// <summary>
/// In-memory <see cref="ITransactionRunner"/> with the semantics of the real <c>TransactionRunner</c>:
/// <list type="bullet">
/// <item>Fakes stage their persistent changes with <see cref="Stage"/>; the changes become visible only when the
/// transaction commits.</item>
/// <item><see cref="ExecuteAsync{TResult}"/> commits on success and discards everything on an exception; a nested
/// call joins the outer transaction.</item>
/// <item><see cref="ExecuteWithOutcomeAsync{TResult}"/> commits or discards according to the
/// <see cref="TransactionOutcome{TResult}"/>, discards on an exception, and refuses to run inside another
/// transaction.</item>
/// <item>A change staged outside any transaction is never saved (as with an unsaved EF change) and clears
/// <see cref="AllInside"/>.</item>
/// </list>
/// </summary>
public sealed class FakeTransactionRunner : ITransactionRunner
{
    private List<Action>? _pending;

    /// <summary>Outermost transactions started.</summary>
    public int Runs { get; private set; }

    public int Commits { get; private set; }

    public int Rollbacks { get; private set; }

    public bool Active => _pending is not null;

    /// <summary>Whether every call reported through <see cref="Touch"/> or <see cref="Stage"/> ran inside a transaction.</summary>
    public bool AllInside { get; private set; } = true;

    /// <summary>Records a call that must run inside the transaction (reads, locks).</summary>
    public void Touch() => AllInside &= Active;

    /// <summary>Stages a persistent change: applied on commit, discarded on rollback, an exception or outside a transaction.</summary>
    public void Stage(Action apply)
    {
        ArgumentNullException.ThrowIfNull(apply);
        Touch();
        _pending?.Add(apply);
    }

    public async Task<TResult> ExecuteAsync<TResult>(Func<CancellationToken, Task<TResult>> operation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (Active)
        {
            // Nested call: the outer transaction commits or rolls back.
            return await operation(cancellationToken);
        }

        Begin();
        try
        {
            var result = await operation(cancellationToken);
            Commit();
            return result;
        }
        catch
        {
            Rollback();
            throw;
        }
    }

    public async Task<TResult> ExecuteWithOutcomeAsync<TResult>(Func<CancellationToken, Task<TransactionOutcome<TResult>>> operation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (Active)
        {
            throw new InvalidOperationException("A transaction with an explicit outcome cannot run inside another transaction.");
        }

        Begin();
        try
        {
            var outcome = await operation(cancellationToken);
            if (outcome.ShouldCommit)
            {
                Commit();
            }
            else
            {
                Rollback();
            }

            return outcome.Value;
        }
        catch
        {
            if (Active)
            {
                Rollback();
            }

            throw;
        }
    }

    public Task ExecuteAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken = default) =>
        ExecuteAsync(async token =>
        {
            await operation(token);
            return true;
        }, cancellationToken);

    private void Begin()
    {
        Runs++;
        _pending = [];
    }

    private void Commit()
    {
        var pending = _pending!;
        _pending = null;
        foreach (var apply in pending)
        {
            apply();
        }

        Commits++;
    }

    private void Rollback()
    {
        _pending = null;
        Rollbacks++;
    }
}
