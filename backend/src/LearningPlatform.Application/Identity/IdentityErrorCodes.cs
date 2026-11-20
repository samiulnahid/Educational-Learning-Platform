namespace LearningPlatform.Application.Identity;

/// <summary>Stable error codes of the identity module (<c>&lt;module&gt;.&lt;entity&gt;.&lt;reason&gt;</c>).</summary>
public static class IdentityErrorCodes
{
    public const string BootstrapInvalidConfiguration = "identity.bootstrap.invalid_configuration";
    public const string SuperAdminExists = "identity.bootstrap.superadmin_exists";

    /// <summary>Break-glass (S2.5-11): the confirmation is missing or does not repeat the account's email exactly.</summary>
    public const string TwoFactorResetNotConfirmed = "identity.two_factor_reset.not_confirmed";

    /// <summary>Break-glass (S2.5-11): no SuperAdmin account with this email exists.</summary>
    public const string TwoFactorResetAccountNotFound = "identity.two_factor_reset.account_not_found";

    /// <summary>Break-glass (S2.5-11): the SuperAdmin has no two-factor authentication enabled; nothing changed.</summary>
    public const string TwoFactorResetNotEnrolled = "identity.two_factor_reset.not_enrolled";
    public const string AccountInvalid = "identity.account.invalid";
    public const string EmailTaken = "identity.account.email_taken";

    /// <summary>Identity's password policy rejected a new password (internal; answered as <c>validation.failed</c>).</summary>
    public const string PasswordRejected = "identity.password.rejected";

    /// <summary>The signed-in user may not create this type of account (403).</summary>
    public const string InvitationTypeForbidden = "identity.invitation.type_forbidden";

    /// <summary>No pending invitation that the caller may manage exists for this account (404).</summary>
    public const string InvitationNotFound = "identity.invitation.not_found";

    /// <summary>The account does not exist, was deleted, or is not visible to the caller (404, S1.5).</summary>
    public const string UserNotFound = "identity.user.not_found";

    /// <summary>Users cannot change their own status or revoke their own sessions through user management (422, S1.5b, S1.6b).</summary>
    public const string UserSelfChangeForbidden = "identity.user.self_change_forbidden";

    /// <summary>The last active SuperAdmin cannot be changed (422, S1.5b; checked under the SuperAdmin role lock).</summary>
    public const string UserLastSuperAdmin = "identity.user.last_superadmin";

    /// <summary>SuperAdmin accounts cannot be changed through user management (422, approved S1.5 decision 5).</summary>
    public const string UserSuperAdminProtected = "identity.user.superadmin_protected";

    /// <summary>Only SuperAdmin may block or unblock an account (403, security-zone §3.2).</summary>
    public const string UserUnblockForbidden = "identity.user.unblock_forbidden";

    /// <summary>No role has this id (404, S2.1c, R3).</summary>
    public const string RoleNotFound = "identity.role.not_found";

    /// <summary>SuperAdmin holds every permission implicitly; its mapping cannot be changed (422, S2.1c, R3, decision 2).</summary>
    public const string RoleSuperAdminProtected = "identity.role.superadmin_protected";

    /// <summary>Student holds no permissions; its mapping cannot be changed (422, S2.1c; only AcademicAdmin and Marketing are targets, N3).</summary>
    public const string RoleNotEditable = "identity.role.not_editable";

    /// <summary>A requested permission is SuperAdmin-only (422, S2.1c, R3, decision 3, R1).</summary>
    public const string RolePermissionNotDelegable = "identity.role.permission_not_delegable";

    /// <summary>A delegable permission that the per-role delegation policy does not allow for this role (OB-59).</summary>
    public const string RolePermissionNotDelegableToRole = "identity.role.permission_not_delegable_to_role";

    /// <summary>SuperAdmin has every class without stored rows; its class access is not managed (422, S4.3, constraint 4).</summary>
    public const string ClassAccessSuperAdminImplicit = "identity.class_access.superadmin_implicit";

    /// <summary>The account's role holds no class access (422, S4.3); only AcademicAdmin, Marketing and Student do.</summary>
    public const string ClassAccessRoleNotEligible = "identity.class_access.role_not_eligible";
}
