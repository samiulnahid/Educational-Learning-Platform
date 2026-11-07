namespace LearningPlatform.Domain.Identity;

/// <summary>
/// Whether an account's status allows it to be used (security-zone §3.2): <c>Active</c>, or
/// <c>Suspended</c> once <c>suspended_until</c> has passed. <c>Blocked</c>, <c>Disabled</c> and an
/// open-ended suspension never allow it. Lockout is separate and is not checked here.
/// </summary>
public static class AccountAccess
{
    public static bool IsAllowed(AccountStatus status, DateTimeOffset? suspendedUntil, DateTimeOffset now) =>
        status switch
        {
            AccountStatus.Active => true,
            AccountStatus.Suspended => suspendedUntil is { } until && until <= now,
            _ => false,
        };
}
