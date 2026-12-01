namespace LearningPlatform.Application.Identity.Accounts;

/// <summary>
/// The account row lock for other modules (modules talk only through Application interfaces, as with
/// <c>IAcademicAnchors</c>). It is the same <c>FOR UPDATE</c> lock on the user's row that the account-token flows take
/// first, so work that must serialize with them per account (G1 Email Outbox enqueue) takes it before any lock of its
/// own. Inside a transaction (<c>ITransactionRunner</c>) only: it refuses, before any SQL, to run outside one.
/// </summary>
public interface IAccountRowLock
{
    /// <summary>
    /// Locks the account's row until the caller's transaction ends and returns <c>true</c>; returns <c>false</c> when no
    /// such account exists or it is soft-deleted (nothing is locked then).
    /// </summary>
    Task<bool> LockExistingAccountAsync(Guid userId, CancellationToken cancellationToken = default);
}
