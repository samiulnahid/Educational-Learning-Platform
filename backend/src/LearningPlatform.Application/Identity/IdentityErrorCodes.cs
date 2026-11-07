namespace LearningPlatform.Application.Identity;

/// <summary>Stable error codes of the identity module (<c>&lt;module&gt;.&lt;entity&gt;.&lt;reason&gt;</c>).</summary>
public static class IdentityErrorCodes
{
    public const string BootstrapInvalidConfiguration = "identity.bootstrap.invalid_configuration";
    public const string SuperAdminExists = "identity.bootstrap.superadmin_exists";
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
}
