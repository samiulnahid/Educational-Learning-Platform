using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.PasswordReset;

/// <summary>
/// Which accounts may reset their password (approved S1.4b): accounts that could sign in with a password.
/// The account exists and is not deleted, its status allows use (<c>Active</c>, or <c>Suspended</c> once
/// <c>suspended_until</c> has passed), its email is confirmed and it has a password (an invited account that
/// never accepted has none). A lockout does not prevent a reset; the reset clears it.
/// </summary>
public static class PasswordResetEligibility
{
    public const string UnknownAccount = "unknown_account";
    public const string AccountInactive = "account_inactive";
    public const string EmailNotConfirmed = "email_not_confirmed";
    public const string NoPassword = "no_password";

    /// <returns><c>null</c> when eligible; otherwise the audit reason (never sent to clients).</returns>
    public static string? Check(PasswordResetAccount? account, DateTimeOffset now) => account switch
    {
        null => UnknownAccount,
        _ when !AccountAccess.IsAllowed(account.Status, account.SuspendedUntil, now) => AccountInactive,
        { EmailConfirmed: false } => EmailNotConfirmed,
        { HasPassword: false } => NoPassword,
        _ => null,
    };
}
