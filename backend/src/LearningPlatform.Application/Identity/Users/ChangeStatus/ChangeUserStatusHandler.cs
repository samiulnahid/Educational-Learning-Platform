using FluentValidation;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Users.ChangeStatus;

/// <summary>
/// Who may change whose status (security-zone §3.2, §7; approved S1.5 decision 5). Any status may follow any
/// other, including itself (the reason or end is updated), with these restrictions:
/// <list type="bullet">
/// <item>nobody changes their own status (422);</item>
/// <item>SuperAdmin accounts are never changed through user management, and the last active SuperAdmin is
/// checked under the SuperAdmin role lock (422);</item>
/// <item>only SuperAdmin blocks or unblocks: setting <c>Blocked</c>, or leaving it (403).</item>
/// </list>
/// </summary>
public static class UserStatusPolicy
{
    public static bool IsBlockChange(AccountStatus current, AccountStatus requested) =>
        current == AccountStatus.Blocked || requested == AccountStatus.Blocked;

    public static bool MayBlockOrUnblock(string? callerRole) => callerRole == SystemRoles.SuperAdmin;
}

/// <summary>Errors of the status change.</summary>
public static class UserStatusErrors
{
    public static readonly Error SelfChange =
        Error.BusinessRule(IdentityErrorCodes.UserSelfChangeForbidden, "You cannot do this to your own account.");

    public static readonly Error LastSuperAdmin =
        Error.BusinessRule(IdentityErrorCodes.UserLastSuperAdmin, "The last active SuperAdmin account cannot be changed.");

    public static readonly Error SuperAdminProtected =
        Error.BusinessRule(IdentityErrorCodes.UserSuperAdminProtected, "SuperAdmin accounts cannot be changed through user management.");

    public static readonly Error UnblockForbidden =
        Error.Forbidden(IdentityErrorCodes.UserUnblockForbidden, "Only a SuperAdmin can block or unblock an account.");
}

/// <summary>
/// The status-change body (S1.5b): a known status (exact name), a reason of 1–500 characters (no control
/// characters) for <c>Suspended</c>, <c>Blocked</c> and <c>Disabled</c>, and an optional end only for
/// <c>Suspended</c>, in the future by the injected clock. Messages are FluentValidation's built-in, localized
/// texts and never echo the values.
/// </summary>
internal sealed class ChangeUserStatusRequestValidator : AbstractValidator<ChangeUserStatusRequest>
{
    public ChangeUserStatusRequestValidator(TimeProvider timeProvider)
    {
        RuleFor(request => request.Status)
            .NotEmpty()
            .Must(status => Enum.GetNames<AccountStatus>().Contains(status, StringComparer.Ordinal));

        When(request => Enum.TryParse<AccountStatus>(request.Status, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed), () =>
        {
            RuleFor(request => request.Reason)
                .Must((request, reason) => AccountStatusRules.IsValidReason(Enum.Parse<AccountStatus>(request.Status), reason));
            RuleFor(request => request.SuspendedUntil)
                .Must((request, until) => AccountStatusRules.IsValidEnd(Enum.Parse<AccountStatus>(request.Status), until, timeProvider.GetUtcNow()));
        });
    }
}

/// <summary>
/// <c>POST /api/v1/users/{id}/status</c> (S1.5b). The endpoint requires <c>users.manage-status</c>; the handler
/// applies the visibility rule (only SuperAdmin sees accounts, others get <c>404</c>) and
/// <see cref="UserStatusPolicy"/>. One transaction with an explicit outcome, user row first:
/// <list type="number">
/// <item>Lock the target's row (<c>404</c> when unknown or deleted). For a SuperAdmin target, then take the SuperAdmin
/// role's advisory lock and refuse (last active SuperAdmin, or SuperAdmin protected).</item>
/// <item>Stage the new status (reason cleared for <c>Active</c>). The security stamp is not changed.</item>
/// <item>For any non-active result: supersede every outstanding account token of every purpose and revoke every
/// session and refresh-token family (<c>account_status_changed</c>).</item>
/// <item>Audit <c>identity.user_status_changed</c> and commit everything together.</item>
/// </list>
/// Any refusal rolls back, so nothing changes. Returning to <c>Active</c> restores no session or token.
/// </summary>
public sealed class ChangeUserStatusHandler(
    ITransactionRunner transactions,
    IUserAccountService accounts,
    IAccountTokenStore tokens,
    ISessionStore sessions,
    IAuditLog auditLog,
    IUserReadQueries queries,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
{
    public const string AuditAction = "identity.user_status_changed";

    public async Task<Result<UserDetailResponse>> HandleAsync(Guid userId, ChangeUserStatusRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (ManagedAccountGuard.CheckCaller(currentUser, userId) is { } refused)
        {
            return refused;
        }

        var requested = Enum.Parse<AccountStatus>(request.Status);
        var changed = await transactions.ExecuteWithOutcomeAsync<Result>(async ct =>
        {
            var target = await ManagedAccountGuard.LockTargetAsync(accounts, userId, ct);
            if (target.IsFailure)
            {
                return TransactionOutcome<Result>.Rollback(target.Error!);
            }

            var account = target.Value;

            if (UserStatusPolicy.IsBlockChange(account.Status, requested) && !UserStatusPolicy.MayBlockOrUnblock(currentUser.Role))
            {
                return TransactionOutcome<Result>.Rollback(UserStatusErrors.UnblockForbidden);
            }

            var reason = AccountStatusRules.RequiresReason(requested) ? request.Reason!.Trim() : null;
            var until = AccountStatusRules.AllowsEnd(requested) ? request.SuspendedUntil : null;
            await accounts.ChangeStatusAsync(account.Id, requested, reason, until, ct);

            var superseded = 0;
            var revoked = 0;
            if (requested != AccountStatus.Active)
            {
                superseded = await tokens.SupersedeAllAsync(account.Id, ct);
                revoked = await sessions.RevokeAllForUserAsync(account.Id, SessionRevocationReasons.AccountStatusChanged, ct);
            }

            auditLog.Record(new AuditEvent(AuditAction, AuditOutcome.Success)
            {
                ActorRole = currentUser.Role,
                EntityType = "user",
                EntityId = account.Id.ToString(),
                Changes = new Dictionary<string, object?>
                {
                    ["status"] = new Dictionary<string, object?> { ["from"] = account.Status.ToString(), ["to"] = requested.ToString() },
                    ["statusReason"] = new Dictionary<string, object?> { ["from"] = account.StatusReason, ["to"] = reason },
                    ["suspendedUntil"] = new Dictionary<string, object?> { ["from"] = account.SuspendedUntil, ["to"] = until },
                },
                Metadata = new Dictionary<string, object?>
                {
                    ["revokedSessions"] = revoked,
                    ["superseded"] = superseded,
                },
            });
            return TransactionOutcome<Result>.Commit(Result.Success());
        }, cancellationToken);

        if (changed.IsFailure)
        {
            return changed.Error!;
        }

        var detail = await queries.GetAsync(userId, timeProvider.GetUtcNow(), cancellationToken);
        return detail is null ? GetUserHandler.NotFound : detail;
    }
}
