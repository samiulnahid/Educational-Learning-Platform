using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Invitations;

/// <summary>
/// Who may invite whom (security-zone §3.3; approved S1 rules). The client sends an account <b>type</b>; the role
/// is derived here, never taken from the request.
/// <list type="bullet">
/// <item>S1: SuperAdmin invites AcademicAdmin. Nothing else.</item>
/// <item>SuperAdmin is never invitable (it is assigned only by the bootstrap command).</item>
/// <item>Marketing (Layer 1 by SuperAdmin, Layer 2 by Layer 1) and Student invitations arrive in S3/S4.</item>
/// </list>
/// Enforced in the backend for create and resend, in addition to the <c>users.invite</c> permission.
/// </summary>
public static class InvitationPolicy
{
    /// <summary>The role an inviter with <paramref name="inviterRole"/> may give a <paramref name="type"/> account, or <c>null</c>.</summary>
    public static Guid? RoleFor(string? inviterRole, string? type) => (inviterRole, type) switch
    {
        (SystemRoles.SuperAdmin, InvitationTypes.AcademicAdmin) => SystemRoles.AcademicAdminId,
        _ => null,
    };

    /// <summary>Whether an inviter with <paramref name="inviterRole"/> may manage (resend) invitations for accounts with <paramref name="roleId"/>.</summary>
    public static bool CanManage(string? inviterRole, Guid roleId) =>
        roleId != SystemRoles.SuperAdminId
        && InvitationTypes.All.Any(type => RoleFor(inviterRole, type) == roleId);
}

/// <summary>
/// Whether an account's invitation is still pending (approved S1.4b): the account exists and is not deleted, its
/// status allows use, it has no password and its email is not confirmed. Accepting needs a pending invitation.
/// </summary>
public static class InvitationEligibility
{
    public const string UnknownAccount = "unknown_account";
    public const string AccountInactive = "account_inactive";
    public const string AlreadyAccepted = "already_accepted";

    /// <returns><c>null</c> when pending; otherwise the audit reason (never sent to clients).</returns>
    public static string? CheckPending(InvitationAccount? account, DateTimeOffset now) => account switch
    {
        null => UnknownAccount,
        _ when !AccountAccess.IsAllowed(account.Status, account.SuspendedUntil, now) => AccountInactive,
        { HasPassword: true } or { EmailConfirmed: true } => AlreadyAccepted,
        _ => null,
    };
}
