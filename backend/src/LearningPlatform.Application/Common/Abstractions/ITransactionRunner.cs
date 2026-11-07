namespace LearningPlatform.Application.Common.Abstractions;

/// <summary>
/// Runs several writes as one atomic database transaction (decision D17), for example a user, its
/// profile and the audit event of their creation. Pending changes are saved before the transaction
/// commits; if the operation throws, nothing is committed. A call inside an already running
/// transaction joins it.
/// </summary>
public interface ITransactionRunner
{
    Task<TResult> ExecuteAsync<TResult>(
        Func<CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken = default);

    Task ExecuteAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs the operation in its own transaction and lets it decide explicitly whether to commit or roll
    /// back (S1.4c), for account operations whose earlier writes must be undone when a later step fails,
    /// e.g. a consumed token when Identity rejects the new password. On
    /// <see cref="TransactionOutcome{TResult}.Rollback"/> nothing is saved and every tracked change is
    /// discarded. Cannot be nested in another transaction (a partial rollback is not possible).
    /// </summary>
    Task<TResult> ExecuteWithOutcomeAsync<TResult>(
        Func<CancellationToken, Task<TransactionOutcome<TResult>>> operation,
        CancellationToken cancellationToken = default);
}

/// <summary>The explicit result of a transaction: commit or roll back, with the value to return either way.</summary>
public sealed record TransactionOutcome<TResult>
{
    private TransactionOutcome(TResult value, bool commit)
    {
        Value = value;
        ShouldCommit = commit;
    }

    public TResult Value { get; }

    public bool ShouldCommit { get; }

    public static TransactionOutcome<TResult> Commit(TResult value) => new(value, commit: true);

    public static TransactionOutcome<TResult> Rollback(TResult value) => new(value, commit: false);
}
