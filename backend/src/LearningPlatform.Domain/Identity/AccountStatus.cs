namespace LearningPlatform.Domain.Identity;

/// <summary>
/// Account status (security-zone §3.2). Automatic lockout after failed sign-ins is separate and is
/// not a status. Stored as text.
/// </summary>
public enum AccountStatus
{
    /// <summary>Normal; sign-in allowed.</summary>
    Active,

    /// <summary>Temporary restriction with a reason and optional end date.</summary>
    Suspended,

    /// <summary>Security or abuse block; only SuperAdmin unblocks.</summary>
    Blocked,

    /// <summary>Deactivated account (e.g. staff who left).</summary>
    Disabled,
}
