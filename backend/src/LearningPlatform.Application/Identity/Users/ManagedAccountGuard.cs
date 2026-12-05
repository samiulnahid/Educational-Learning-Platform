using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.Users.ChangeStatus;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Users;

/// <summary>
/// The target rules shared by the user-management actions on another account (status change S1.5b, session
/// revocation S1.6b; security-zone §7, approved S1.5 decisions 5 and 9):
/// <list type="bullet">
/// <item>only SuperAdmin sees accounts; anyone else gets <c>404 identity.user.not_found</c>;</item>
/// <item>nobody acts on their own account (<c>422 identity.user.self_change_forbidden</c>);</item>
/// <item>the target's user row is locked first (the established lock order); unknown or deleted is <c>404</c>;</item>
/// <item>a SuperAdmin target is refused under the SuperAdmin role lock (<c>422 identity.user.last_superadmin</c>
/// when no other active SuperAdmin exists, else <c>422 identity.user.superadmin_protected</c>).</item>
/// </list>
/// </summary>
public static class ManagedAccountGuard
{
    /// <summary>The checks that need no database: visibility and self. <c>null</c> when the caller may continue.</summary>
    public static Error? CheckCaller(ICurrentUser caller, Guid targetUserId)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (!UserVisibility.SeesAllAccounts(caller.Role))
        {
            return GetUserHandler.NotFound;
        }

        return caller.UserId == targetUserId ? UserStatusErrors.SelfChange : null;
    }

    /// <summary>
    /// Locks the target's user row (then, for a SuperAdmin target, takes the SuperAdmin role's advisory lock) and
    /// returns the account, or the refusal. Must run inside <c>ITransactionRunner</c>.
    /// </summary>
    public static async Task<Result<StatusChangeAccount>> LockTargetAsync(IUserAccountService accounts, Guid targetUserId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        var account = await accounts.LockForStatusChangeAsync(targetUserId, cancellationToken);
        if (account is null)
        {
            return GetUserHandler.NotFound;
        }

        if (account.RoleId == SystemRoles.SuperAdminId)
        {
            var others = await accounts.LockAndCountOtherActiveSuperAdminsAsync(account.Id, cancellationToken);
            return others == 0 ? UserStatusErrors.LastSuperAdmin : UserStatusErrors.SuperAdminProtected;
        }

        return account;
    }
}
