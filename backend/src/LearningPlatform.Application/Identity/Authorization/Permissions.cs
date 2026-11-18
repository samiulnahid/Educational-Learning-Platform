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

    /// <summary>Create, edit, translate, reorder, archive, restore and delete academic structure (L1).</summary>
    public const string AcademicManage = "academic.manage";

    /// <summary>Publish and unpublish academic structure, and archive published items (L1; with <see cref="AcademicManage"/>).</summary>
    public const string AcademicPublish = "academic.publish";

    public static IReadOnlyList<string> All { get; } =
    [
        UsersRead, UsersInvite, UsersManageStatus, RolesManage, SessionsManage, AuditRead, MarketingManage, SettingsManage,
        AcademicManage, AcademicPublish,
    ];

    /// <summary>
    /// The catalog as stored in <c>identity.permissions</c> (S2.1a, decisions N1, N2, R1, R2, R7): one entry per
    /// code in <see cref="All"/>, in the same order, each with a fixed id and an explicit delegability. Delegable
    /// permissions are the only ones SuperAdmin may grant to AcademicAdmin or Marketing; every other permission is
    /// held by SuperAdmin alone (the default for new entries). The database enforces the same classification.
    /// Descriptions are technical English for the data; the interface shows translated labels keyed by code.
    /// </summary>
    public static IReadOnlyList<PermissionDefinition> Catalog { get; } =
    [
        PermissionDefinition.Delegable(
            new Guid("00000000-0000-7000-8000-000000000101"), UsersRead, PermissionGroups.Users, "List and view user accounts."),
        PermissionDefinition.SuperAdminOnly(
            new Guid("00000000-0000-7000-8000-000000000102"), UsersInvite, PermissionGroups.Users, "Invite user accounts."),
        PermissionDefinition.Delegable(
            new Guid("00000000-0000-7000-8000-000000000103"), UsersManageStatus, PermissionGroups.Users, "Change the status of user accounts."),
        PermissionDefinition.SuperAdminOnly(
            new Guid("00000000-0000-7000-8000-000000000104"), RolesManage, PermissionGroups.Roles, "Manage role permissions."),
        PermissionDefinition.SuperAdminOnly(
            new Guid("00000000-0000-7000-8000-000000000105"), SessionsManage, PermissionGroups.Sessions, "Revoke other users' sessions."),
        // Temporarily not delegable (R1): it becomes delegable only after SZ-07 decision 6 defines audit access,
        // visible fields and privacy rules, as a separately approved change.
        PermissionDefinition.SuperAdminOnly(
            new Guid("00000000-0000-7000-8000-000000000106"), AuditRead, PermissionGroups.Audit, "Read the audit log."),
        PermissionDefinition.Delegable(
            new Guid("00000000-0000-7000-8000-000000000107"), MarketingManage, PermissionGroups.Marketing, "Manage marketing profiles."),
        PermissionDefinition.SuperAdminOnly(
            new Guid("00000000-0000-7000-8000-000000000108"), SettingsManage, PermissionGroups.Settings, "Manage platform settings."),
        // L1 (L1-B §7, owner decision 6): both delegable; no role mapping is seeded (SuperAdmin grants them).
        PermissionDefinition.Delegable(
            new Guid("00000000-0000-7000-8000-000000000109"), AcademicManage, PermissionGroups.Academic, "Manage the academic structure."),
        PermissionDefinition.Delegable(
            new Guid("00000000-0000-7000-8000-000000000110"), AcademicPublish, PermissionGroups.Academic, "Publish and unpublish academic structure items."),
    ];
}

/// <summary>The permission groups (R2): stable identifiers, never shown to users as text.</summary>
public static class PermissionGroups
{
    public const string Users = "users";
    public const string Sessions = "sessions";
    public const string Roles = "roles";
    public const string Audit = "audit";
    public const string Marketing = "marketing";
    public const string Settings = "settings";
    public const string Academic = "academic";

    public static IReadOnlyList<string> All { get; } = [Users, Sessions, Roles, Audit, Marketing, Settings, Academic];
}

/// <summary>
/// One catalog entry. It is created only through <see cref="Delegable"/> or <see cref="SuperAdminOnly"/>, so every
/// entry declares its delegability explicitly (N2).
/// </summary>
public sealed record PermissionDefinition
{
    private PermissionDefinition(Guid id, string code, string group, bool isDelegable, string description)
    {
        Id = id;
        Code = code;
        Group = group;
        IsDelegable = isDelegable;
        Description = description;
    }

    /// <summary>Fixed id (R7), identical in code, the migration seed and the tests.</summary>
    public Guid Id { get; }

    /// <summary>Stable identifier, e.g. <c>users.read</c>; never a user-facing label.</summary>
    public string Code { get; }

    public string Group { get; }

    /// <summary>Whether SuperAdmin may grant it to AcademicAdmin or Marketing.</summary>
    public bool IsDelegable { get; }

    /// <summary>Concise technical English description (R2).</summary>
    public string Description { get; }

    public static PermissionDefinition Delegable(Guid id, string code, string group, string description) =>
        new(id, code, group, isDelegable: true, description);

    public static PermissionDefinition SuperAdminOnly(Guid id, string code, string group, string description) =>
        new(id, code, group, isDelegable: false, description);
}

/// <summary>
/// Which permissions a role holds (S2.1b). SuperAdmin implicitly holds every permission and has no stored
/// mappings (decision 2). AcademicAdmin and Marketing hold exactly their stored mappings, read from PostgreSQL on
/// every request without a cache (decision 5). Every other role holds none.
/// </summary>
public static class RolePermissions
{
    /// <summary>
    /// The permissions of <paramref name="role"/>, given the codes stored for that role. Only delegable catalog
    /// codes count, in catalog order; anything else is ignored (the database already rejects it, N1 and R6).
    /// </summary>
    public static IReadOnlyList<string> Resolve(string role, IEnumerable<string> storedCodes)
    {
        ArgumentNullException.ThrowIfNull(storedCodes);
        if (string.Equals(role, SystemRoles.SuperAdmin, StringComparison.Ordinal))
        {
            return Permissions.All;
        }

        if (!string.Equals(role, SystemRoles.AcademicAdmin, StringComparison.Ordinal)
            && !string.Equals(role, SystemRoles.Marketing, StringComparison.Ordinal))
        {
            return [];
        }

        var stored = storedCodes.ToHashSet(StringComparer.Ordinal);
        return Permissions.Catalog
            .Where(entry => entry.IsDelegable && stored.Contains(entry.Code))
            .Select(entry => entry.Code)
            .ToArray();
    }
}
