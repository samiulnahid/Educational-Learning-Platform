using LearningPlatform.Application.Common.Results;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Accounts;

/// <summary>
/// Account operations backed by ASP.NET Core Identity, implemented in Infrastructure
/// (security-zone §4). Purpose-built: it has only the methods the use cases need. Changes are
/// staged, never saved here: the caller's <c>ITransactionRunner</c> commits them.
/// </summary>
public interface IUserAccountService
{
    /// <summary>
    /// Takes the SuperAdmin role's transaction-scoped advisory lock (held until the current transaction ends;
    /// backend-architecture.md section 8.1.15), then reports whether any account with the SuperAdmin role exists,
    /// whatever its status or soft-deletion state. The lock serializes concurrent callers. Must run inside
    /// <c>ITransactionRunner</c>.
    /// </summary>
    Task<bool> LockAndCheckSuperAdminExistsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an account with a password: Identity validates the user and the password policy and
    /// hashes the password. The account is staged, not saved. Errors never contain the password.
    /// </summary>
    Task<Result<Guid>> CreateWithPasswordAsync(NewUserAccount account, string password, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stages the user's interface language (<c>null</c> = follow the platform default). Returns <c>false</c>
    /// when the user does not exist or was deleted. Does not change the security stamp: sessions stay valid.
    /// </summary>
    Task<bool> SetPreferredLanguageAsync(Guid userId, string? languageCode, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the account with this email address (normalized like sign-in; deleted accounts count as unknown)
    /// and locks its row until the current transaction ends, or <c>null</c>. Must run inside
    /// <c>ITransactionRunner</c>. Used by forgot-password (S1.4d).
    /// </summary>
    Task<PasswordResetAccount?> LockForPasswordResetAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>The same, by id (reset-password, after the token named the user).</summary>
    Task<PasswordResetAccount?> LockForPasswordResetAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces the password of a locked account: Identity's password policy first (a rejection changes
    /// nothing and returns <c>validation.failed</c>), then the new hash, a new security stamp, and the lockout
    /// state cleared (failure count and lockout end). Staged, not saved. Errors never contain the password.
    /// </summary>
    Task<Result> ResetPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an invited account (S1.4e): no password, email not confirmed, status <c>Active</c>, the given role.
    /// Identity validates it (unique email, among deleted accounts too). Concurrent creations for one address are
    /// serialized, so the second gets <c>identity.account.email_taken</c> instead of a database error. Staged, not
    /// saved; must run inside <c>ITransactionRunner</c>.
    /// </summary>
    Task<Result<Guid>> CreateInvitedAsync(NewUserAccount account, CancellationToken cancellationToken = default);

    /// <summary>
    /// Locks a (not deleted) account's row until the current transaction ends and returns what the invitation use
    /// cases need, or <c>null</c>. Must run inside <c>ITransactionRunner</c>.
    /// </summary>
    Task<InvitationAccount?> LockForInvitationAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Accepts an invitation for a locked account: Identity's password policy first (a rejection changes nothing
    /// and returns <c>identity.password.rejected</c>), then the password hash, the email confirmed and a new security
    /// stamp. The role is never touched. Staged, not saved.
    /// </summary>
    Task<Result> AcceptInvitationAsync(Guid userId, string password, CancellationToken cancellationToken = default);

    /// <summary>
    /// Locks a (not deleted) account's row until the current transaction ends and returns its role and status, or
    /// <c>null</c> (S1.5b). The user row is the first lock of a status change. Must run inside <c>ITransactionRunner</c>.
    /// </summary>
    Task<StatusChangeAccount?> LockForStatusChangeAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes the SuperAdmin role's transaction-scoped advisory lock (held until the current transaction ends; the same
    /// lock the bootstrap takes; callers lock the target user's row first), then counts the other accounts with the
    /// SuperAdmin role that are active (not deleted, status <c>Active</c>). Must run inside <c>ITransactionRunner</c>.
    /// </summary>
    Task<int> LockAndCountOtherActiveSuperAdminsAsync(Guid exceptUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stages the new status of a locked account (reason cleared for <c>Active</c>, end only for <c>Suspended</c>,
    /// <c>status_changed_at</c> recorded). The security stamp is not changed. Staged, not saved.
    /// </summary>
    Task ChangeStatusAsync(Guid userId, AccountStatus status, string? reason, DateTimeOffset? suspendedUntil, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes the password of a locked account (S1.6c) with Identity: the current password is verified (a failure
    /// counts toward the lockout, with the end set from <c>TimeProvider</c>; while locked out the password is checked
    /// but never accepted), then the new password must pass the policy, then the hash is replaced, the security stamp
    /// renewed and the failure count cleared. Staged, not saved: an <see cref="PasswordChangeOutcome.IncorrectPassword"/>
    /// result is meant to be committed (so failures count), the others to be rolled back on failure.
    /// </summary>
    Task<PasswordChangeResult> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken = default);
}

/// <summary>The outcome of <see cref="IUserAccountService.ChangePasswordAsync"/>.</summary>
public enum PasswordChangeOutcome
{
    Changed,
    IncorrectPassword,
    PasswordRejected,
}

/// <param name="LockedOutNow">This failure started a lockout (for the <c>auth.lockout</c> audit event).</param>
public sealed record PasswordChangeResult(PasswordChangeOutcome Outcome, bool LockedOutNow = false);

/// <summary>What a status change needs to know about an account.</summary>
public sealed record StatusChangeAccount(Guid Id, Guid RoleId, AccountStatus Status, string? StatusReason, DateTimeOffset? SuspendedUntil);

/// <summary>What the invitation use cases need to know about an account (no secrets).</summary>
public sealed record InvitationAccount(
    Guid Id,
    string Email,
    string FullName,
    string? PreferredLanguageCode,
    Guid RoleId,
    AccountStatus Status,
    DateTimeOffset? SuspendedUntil,
    bool EmailConfirmed,
    bool HasPassword);

/// <summary>What the password-reset use cases need to know about an account (no secrets).</summary>
public sealed record PasswordResetAccount(
    Guid Id,
    string Email,
    string FullName,
    string? PreferredLanguageCode,
    AccountStatus Status,
    DateTimeOffset? SuspendedUntil,
    bool EmailConfirmed,
    bool HasPassword);

/// <summary>A new account's data (the password is passed separately and never stored here).</summary>
public sealed record NewUserAccount(
    string Email,
    string FullName,
    Guid RoleId,
    string? PreferredLanguageCode,
    bool EmailConfirmed);
