using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Authorization;

/// <summary>
/// The code-defined permission catalog (approved decision D-2; initial list in security-zone §7).
/// Permissions are never placed in the access token; they are resolved on the server.
/// </summary>
public static class Permissions
{
    public const string UsersRead = "users.read";
    public const string UsersInvite = "users.invite";
    public const string UsersManageStatus = "users.manage-status";
    public const string RolesManage = "roles.manage";
    public const string SessionsManage = "sessions.manage";
    public const string AuditRead = "audit.read";
    public const string MarketingManage = "marketing.manage";
    public const string SettingsManage = "settings.manage";

    public static IReadOnlyList<string> All { get; } =
    [
        UsersRead, UsersInvite, UsersManageStatus, RolesManage, SessionsManage, AuditRead, MarketingManage, SettingsManage,
    ];
}

/// <summary>
/// Which permissions a role holds. SuperAdmin implicitly holds every permission. Other roles hold only
/// explicitly granted permissions; until the role-permission tables of SZ-03 (S2) exist, none are granted.
/// </summary>
public static class RolePermissions
{
    public static IReadOnlyList<string> For(string role) =>
        string.Equals(role, SystemRoles.SuperAdmin, StringComparison.Ordinal) ? Permissions.All : [];
}
