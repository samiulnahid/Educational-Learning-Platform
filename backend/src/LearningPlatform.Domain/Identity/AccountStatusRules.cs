namespace LearningPlatform.Domain.Identity;

/// <summary>
/// What an account status carries (security-zone §3.2; approved S1.5 decisions 6–7):
/// <list type="bullet">
/// <item><c>Suspended</c>, <c>Blocked</c> and <c>Disabled</c> need a reason (1–500 characters, no control
/// characters); <c>Active</c> has none (it is cleared on return).</item>
/// <item>Only <c>Suspended</c> may have an end (<c>suspended_until</c>), and only one in the future; once it has
/// passed the account can be used again (<see cref="AccountAccess"/>) although the stored status stays
/// <c>Suspended</c>.</item>
/// </list>
/// </summary>
public static class AccountStatusRules
{
    public const int ReasonMaxLength = AccountLimits.StatusReasonMaxLength;

    public static bool RequiresReason(AccountStatus status) => status != AccountStatus.Active;

    public static bool AllowsEnd(AccountStatus status) => status == AccountStatus.Suspended;

    /// <summary>Whether the reason is acceptable for <paramref name="status"/> (it is ignored for <c>Active</c>).</summary>
    public static bool IsValidReason(AccountStatus status, string? reason) =>
        !RequiresReason(status)
        || (reason is not null
            && reason.Trim().Length is > 0 and <= ReasonMaxLength
            && !reason.Any(char.IsControl));

    /// <summary>Whether the end is acceptable for <paramref name="status"/>: none, or a future one for <c>Suspended</c>.</summary>
    public static bool IsValidEnd(AccountStatus status, DateTimeOffset? suspendedUntil, DateTimeOffset now) =>
        suspendedUntil is null || (AllowsEnd(status) && suspendedUntil > now);
}
