namespace LearningPlatform.Domain.Identity;

/// <summary>
/// One class assigned to an AcademicAdmin or Marketing account (SZ-04, S4-D5, S4-D7; <c>identity.user_class_access</c>).
/// The assigned account's role is stored with the row, and the database enforces it twice: a check constraint allows only
/// AcademicAdmin and Marketing, and a composite foreign key (<c>user_id</c>, <c>role_id</c>) → <c>users (id, role_id)</c>
/// requires it to be the account's actual role. SuperAdmin has every class without rows; Students use
/// <see cref="StudentClassAccess"/>. A revocation removes the row (full-set replacement, S4-D10); the history is kept in
/// the audit log by the use case (S4.3). Existing accounts get no rows (default deny, S4-D4).
/// </summary>
public sealed class UserClassAccess
{
    private UserClassAccess()
    {
    }

    public UserClassAccess(Guid userId, Guid roleId, Guid classId, Guid grantedBy, DateTimeOffset grantedAt)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A class assignment belongs to a user.", nameof(userId));
        }

        if (!IsAssignableRole(roleId))
        {
            throw new ArgumentException("Only AcademicAdmin and Marketing accounts hold class assignments.", nameof(roleId));
        }

        if (classId == Guid.Empty)
        {
            throw new ArgumentException("A class assignment needs a class.", nameof(classId));
        }

        if (grantedBy == Guid.Empty)
        {
            throw new ArgumentException("A class assignment records who granted it.", nameof(grantedBy));
        }

        UserId = userId;
        RoleId = roleId;
        ClassId = classId;
        GrantedBy = grantedBy;
        GrantedAt = grantedAt;
    }

    /// <summary>The roles that can hold class assignments (S4-D7): AcademicAdmin and Marketing.</summary>
    public static IReadOnlyList<Guid> AssignableRoleIds { get; } = [SystemRoles.AcademicAdminId, SystemRoles.MarketingId];

    public Guid UserId { get; private set; }

    /// <summary>The assigned account's role, as in <c>users.role_id</c> (checked by the composite foreign key).</summary>
    public Guid RoleId { get; private set; }

    /// <summary>A canonical <c>academic.classes</c> id.</summary>
    public Guid ClassId { get; private set; }

    /// <summary>The SuperAdmin who granted the class (only SuperAdmin manages class access in S4, OB-2).</summary>
    public Guid GrantedBy { get; private set; }

    public DateTimeOffset GrantedAt { get; private set; }

    public static bool IsAssignableRole(Guid roleId) => AssignableRoleIds.Contains(roleId);
}
