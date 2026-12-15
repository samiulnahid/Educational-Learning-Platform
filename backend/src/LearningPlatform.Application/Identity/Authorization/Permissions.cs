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

    /// <summary>
    /// Grant and revoke class access (S4-D2, S4.1b): the class assignments of AcademicAdmin and Marketing accounts and the
    /// approved class access of Students. SuperAdmin only (OB-2), never delegable (OB-59).
    /// </summary>
    public const string UsersManageClassAccess = "users.manage-class-access";

    /// <summary>
    /// C0 (OB-36): author content (create items and versions, edit and submit one's own Drafts, retract and archive
    /// one's own versions). Each version has exactly one author.
    /// </summary>
    public const string ContentAuthor = "content.author";

    /// <summary>
    /// C0 (OB-36, OB-38, OB-40): review content: request a revision, the one-step Approve &amp; Publish, and restore an
    /// earlier approved version. Never on one's own version (I-11), SuperAdmin included.
    /// </summary>
    public const string ContentReview = "content.review";

    /// <summary>C0 (OB-40, C5): withdraw a Published version (with a reason; authors included) and archive items.</summary>
    public const string ContentWithdraw = "content.withdraw";

    /// <summary>
    /// C.2 (owner requirement 2026-11-25; decisions of 2026-12-14): set or clear the free-preview designation of a content
    /// item. A preview opens only that item's published text to Students with approved class access, never its files,
    /// other items or the course. Audited; no numeric limit.
    /// </summary>
    public const string ContentPreview = "content.preview";

    /// <summary>
    /// L4/L5 (approved 2026-12-14): create, edit, publish, unpublish and archive rule-based practice quizzes. Questions
    /// themselves are governed content (<see cref="ContentAuthor"/>, <see cref="ContentReview"/>); the free-preview
    /// designation of a quiz still needs <see cref="ContentPreview"/>. Delegable to AcademicAdmin only (OB-59).
    /// </summary>
    public const string QuizManage = "quiz.manage";

    /// <summary>
    /// L6.1 (owner decisions 2026-12-15): create, schedule and edit timed tests, reserve questions for tests (and release
    /// them), and publish, unpublish and archive tests. The author never publishes their own test (another holder reviews
    /// and publishes it, SuperAdmin included). The free-preview designation of a test still needs
    /// <see cref="ContentPreview"/>. Delegable to AcademicAdmin only (OB-59).
    /// </summary>
    public const string ExamManage = "exam.manage";

    /// <summary>
    /// L6 (owner decisions 2026-12-15): grade written (CQ) answers manually. Catalogued with L6.1 so it can be delegated;
    /// no endpoint uses it before L6.3. Delegable to AcademicAdmin only (OB-59).
    /// </summary>
    public const string ExamGrade = "exam.grade";

    public static IReadOnlyList<string> All { get; } =
    [
        UsersRead, UsersInvite, UsersManageStatus, RolesManage, SessionsManage, AuditRead, MarketingManage, SettingsManage,
        AcademicManage, AcademicPublish, UsersManageClassAccess, ContentAuthor, ContentReview, ContentWithdraw, ContentPreview,
        QuizManage, ExamManage, ExamGrade,
    ];

    /// <summary>
    /// The catalog as stored in <c>identity.permissions</c> (S2.1a, decisions N1, N2, R1, R2, R7): one entry per
    /// code in <see cref="All"/>, in the same order, each with a fixed id and an explicit delegation policy.
    /// <para><b>Per-role delegation policy (owner decision OB-59, 2026-11-19):</b> every delegable entry names the
    /// exact roles SuperAdmin may grant it to. The policy is seeded into <c>identity.permission_role_eligibility</c>
    /// and enforced by the database. Academic structure permissions (and, later, the content author, review and
    /// publish permissions) go only to AcademicAdmin. Marketing receives only its explicitly defined marketing
    /// permissions. The user permissions go only to AcademicAdmin. Everything else is held by SuperAdmin alone (the
    /// default for new entries). SuperAdmin's own authority is unchanged: it holds every permission implicitly.</para>
    /// Descriptions are technical English for the data; the interface shows translated labels keyed by code.
    /// </summary>
    public static IReadOnlyList<PermissionDefinition> Catalog { get; } =
    [
        PermissionDefinition.Delegable(
            new Guid("00000000-0000-7000-8000-000000000101"), UsersRead, PermissionGroups.Users, "List and view user accounts.",
            SystemRoles.AcademicAdminId),
        PermissionDefinition.SuperAdminOnly(
            new Guid("00000000-0000-7000-8000-000000000102"), UsersInvite, PermissionGroups.Users, "Invite user accounts."),
        PermissionDefinition.Delegable(
            new Guid("00000000-0000-7000-8000-000000000103"), UsersManageStatus, PermissionGroups.Users, "Change the status of user accounts.",
            SystemRoles.AcademicAdminId),
        PermissionDefinition.SuperAdminOnly(
            new Guid("00000000-0000-7000-8000-000000000104"), RolesManage, PermissionGroups.Roles, "Manage role permissions."),
        PermissionDefinition.SuperAdminOnly(
            new Guid("00000000-0000-7000-8000-000000000105"), SessionsManage, PermissionGroups.Sessions, "Revoke other users' sessions."),
        // Temporarily not delegable (R1): it becomes delegable only after SZ-07 decision 6 defines audit access,
        // visible fields and privacy rules, as a separately approved change.
        PermissionDefinition.SuperAdminOnly(
            new Guid("00000000-0000-7000-8000-000000000106"), AuditRead, PermissionGroups.Audit, "Read the audit log."),
        PermissionDefinition.Delegable(
            new Guid("00000000-0000-7000-8000-000000000107"), MarketingManage, PermissionGroups.Marketing, "Manage marketing profiles.",
            SystemRoles.MarketingId),
        PermissionDefinition.SuperAdminOnly(
            new Guid("00000000-0000-7000-8000-000000000108"), SettingsManage, PermissionGroups.Settings, "Manage platform settings."),
        // L1 (L1-B §7, owner decision 6): both delegable; no role mapping is seeded (SuperAdmin grants them).
        // OB-59: academic structure permissions go to AcademicAdmin only, never to Marketing.
        PermissionDefinition.Delegable(
            new Guid("00000000-0000-7000-8000-000000000109"), AcademicManage, PermissionGroups.Academic, "Manage the academic structure.",
            SystemRoles.AcademicAdminId),
        PermissionDefinition.Delegable(
            new Guid("00000000-0000-7000-8000-000000000110"), AcademicPublish, PermissionGroups.Academic, "Publish and unpublish academic structure items.",
            SystemRoles.AcademicAdminId),
        // S4.1b (S4-D2, OB-2): SuperAdmin only, so no eligibility row exists and no role can be granted it (OB-59).
        PermissionDefinition.SuperAdminOnly(
            new Guid("00000000-0000-7000-8000-000000000111"), UsersManageClassAccess, PermissionGroups.Users, "Grant and revoke class access."),
        // C0 (owner decisions 2026-11-28): the content permissions go to AcademicAdmin only (OB-59); no role mapping is
        // seeded (SuperAdmin grants them). SuperAdmin holds them implicitly but stays bound by reviewer ≠ author (I-11).
        PermissionDefinition.Delegable(
            new Guid("00000000-0000-7000-8000-000000000112"), ContentAuthor, PermissionGroups.Content, "Author learning content.",
            SystemRoles.AcademicAdminId),
        PermissionDefinition.Delegable(
            new Guid("00000000-0000-7000-8000-000000000113"), ContentReview, PermissionGroups.Content, "Review, approve and publish learning content.",
            SystemRoles.AcademicAdminId),
        PermissionDefinition.Delegable(
            new Guid("00000000-0000-7000-8000-000000000114"), ContentWithdraw, PermissionGroups.Content, "Withdraw published learning content and archive content items.",
            SystemRoles.AcademicAdminId),
        // C.2: like the other content permissions, AcademicAdmin only (OB-59); no role mapping is seeded.
        PermissionDefinition.Delegable(
            new Guid("00000000-0000-7000-8000-000000000115"), ContentPreview, PermissionGroups.Content, "Designate content items as free previews for Students.",
            SystemRoles.AcademicAdminId),
        // L4/L5: AcademicAdmin only (OB-59); no role mapping is seeded.
        PermissionDefinition.Delegable(
            new Guid("00000000-0000-7000-8000-000000000116"), QuizManage, PermissionGroups.Quiz, "Configure and publish practice quizzes.",
            SystemRoles.AcademicAdminId),
        // L6.1: AcademicAdmin only (OB-59); no role mapping is seeded.
        PermissionDefinition.Delegable(
            new Guid("00000000-0000-7000-8000-000000000117"), ExamManage, PermissionGroups.Exam, "Schedule, reserve questions for and publish timed tests.",
            SystemRoles.AcademicAdminId),
        PermissionDefinition.Delegable(
            new Guid("00000000-0000-7000-8000-000000000118"), ExamGrade, PermissionGroups.Exam, "Grade written test answers.",
            SystemRoles.AcademicAdminId),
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
    public const string Content = "content";
    public const string Quiz = "quiz";
    public const string Exam = "exam";

    public static IReadOnlyList<string> All { get; } = [Users, Sessions, Roles, Audit, Marketing, Settings, Academic, Content, Quiz, Exam];
}

/// <summary>
/// One catalog entry. It is created only through <see cref="Delegable"/> or <see cref="SuperAdminOnly"/>, so every
/// entry declares its delegation policy explicitly (N2, OB-59): the exact roles it may be granted to, or none.
/// </summary>
public sealed record PermissionDefinition
{
    private PermissionDefinition(Guid id, string code, string group, IReadOnlyList<Guid> delegableTo, string description)
    {
        Id = id;
        Code = code;
        Group = group;
        DelegableTo = delegableTo;
        Description = description;
    }

    /// <summary>Fixed id (R7), identical in code, the migration seed and the tests.</summary>
    public Guid Id { get; }

    /// <summary>Stable identifier, e.g. <c>users.read</c>; never a user-facing label.</summary>
    public string Code { get; }

    public string Group { get; }

    /// <summary>
    /// The roles SuperAdmin may grant it to (OB-59), in fixed role order; empty for a SuperAdmin-only permission.
    /// Only AcademicAdmin and Marketing can appear.
    /// </summary>
    public IReadOnlyList<Guid> DelegableTo { get; }

    /// <summary>Whether SuperAdmin may grant it to any role (derived from <see cref="DelegableTo"/>).</summary>
    public bool IsDelegable => DelegableTo.Count > 0;

    /// <summary>Concise technical English description (R2).</summary>
    public string Description { get; }

    /// <summary>Whether SuperAdmin may grant it to the role with <paramref name="roleId"/>.</summary>
    public bool IsDelegableTo(Guid roleId) => DelegableTo.Contains(roleId);

    /// <summary>
    /// A permission SuperAdmin may grant to exactly <paramref name="roles"/>: at least one, AcademicAdmin and/or
    /// Marketing only, without duplicates.
    /// </summary>
    public static PermissionDefinition Delegable(Guid id, string code, string group, string description, params Guid[] roles)
    {
        ArgumentNullException.ThrowIfNull(roles);
        if (roles.Length == 0 || roles.Distinct().Count() != roles.Length || !roles.All(RolePermission.IsAssignableRole))
        {
            throw new ArgumentException("A delegable permission names one or more distinct roles: AcademicAdmin and/or Marketing.", nameof(roles));
        }

        return new(id, code, group, roles.Order().ToArray(), description);
    }

    public static PermissionDefinition SuperAdminOnly(Guid id, string code, string group, string description) =>
        new(id, code, group, [], description);
}

/// <summary>
/// Which permissions a role holds (S2.1b). SuperAdmin implicitly holds every permission and has no stored
/// mappings (decision 2). AcademicAdmin and Marketing hold exactly those stored mappings that the per-role
/// delegation policy allows (OB-59), read from PostgreSQL on every request without a cache (decision 5). Every other
/// role holds none.
/// </summary>
public static class RolePermissions
{
    /// <summary>
    /// The permissions of <paramref name="role"/>, given the codes stored for that role. Only catalog codes delegable
    /// to that role count, in catalog order; anything else is ignored (the database already rejects it: N1, R6, OB-59).
    /// </summary>
    public static IReadOnlyList<string> Resolve(string role, IEnumerable<string> storedCodes)
    {
        ArgumentNullException.ThrowIfNull(storedCodes);
        if (string.Equals(role, SystemRoles.SuperAdmin, StringComparison.Ordinal))
        {
            return Permissions.All;
        }

        Guid roleId;
        if (string.Equals(role, SystemRoles.AcademicAdmin, StringComparison.Ordinal))
        {
            roleId = SystemRoles.AcademicAdminId;
        }
        else if (string.Equals(role, SystemRoles.Marketing, StringComparison.Ordinal))
        {
            roleId = SystemRoles.MarketingId;
        }
        else
        {
            return [];
        }

        var stored = storedCodes.ToHashSet(StringComparer.Ordinal);
        return Permissions.Catalog
            .Where(entry => entry.IsDelegableTo(roleId) && stored.Contains(entry.Code))
            .Select(entry => entry.Code)
            .ToArray();
    }
}
