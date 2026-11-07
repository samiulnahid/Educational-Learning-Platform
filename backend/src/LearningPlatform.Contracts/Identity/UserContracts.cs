namespace LearningPlatform.Contracts.Identity;

/// <summary>
/// Query of <c>GET /api/v1/users</c> (backend-architecture §7.4 conventions). Every value is optional.
/// </summary>
public sealed record UserListRequest
{
    /// <summary>1-based page number (default 1).</summary>
    public int Page { get; set; } = 1;

    /// <summary>Items per page: 1–100 (default 20).</summary>
    public int PageSize { get; set; } = 20;

    /// <summary>Comma-separated fields from <see cref="UserSortFields"/>; prefix <c>-</c> for descending. Default <c>-createdAt</c>.</summary>
    public string? Sort { get; set; }

    /// <summary>Case-insensitive substring of the email address or the full name; at most 100 characters.</summary>
    public string? Search { get; set; }

    /// <summary>Role name: <c>SuperAdmin</c>, <c>AcademicAdmin</c>, <c>Marketing</c> or <c>Student</c>.</summary>
    public string? Role { get; set; }

    /// <summary>Account status: <c>Active</c>, <c>Suspended</c>, <c>Blocked</c> or <c>Disabled</c>.</summary>
    public string? Status { get; set; }

    /// <summary><c>true</c>: only accounts whose invitation is not accepted yet; <c>false</c>: only the others.</summary>
    public bool? InvitationPending { get; set; }
}

/// <summary>The sort fields <c>GET /api/v1/users</c> accepts (anything else is <c>400</c>).</summary>
public static class UserSortFields
{
    public const string CreatedAt = "createdAt";
    public const string FullName = "fullName";
    public const string Email = "email";
    public const string LastLoginAt = "lastLoginAt";

    /// <summary>The default order: newest accounts first.</summary>
    public const string Default = "-" + CreatedAt;

    public static IReadOnlyList<string> All { get; } = [CreatedAt, FullName, Email, LastLoginAt];
}

/// <summary>An account in the user list. Never contains a password, token, hash, security stamp or lockout counter.</summary>
/// <param name="Id">The account id.</param>
/// <param name="Email">The sign-in email address.</param>
/// <param name="FullName">The account's name.</param>
/// <param name="Role">The role name.</param>
/// <param name="Status">The stored status (<c>Active</c>, <c>Suspended</c>, <c>Blocked</c>, <c>Disabled</c>).</param>
/// <param name="SuspendedUntil">When a suspension ends (UTC); afterwards the account can be used although the status stays <c>Suspended</c>.</param>
/// <param name="EmailConfirmed">Whether the email address is confirmed (set by accepting the invitation).</param>
/// <param name="InvitationPending">The invitation has not been accepted yet (no password, email not confirmed).</param>
/// <param name="LastLoginAt">The last successful sign-in (UTC), if any.</param>
/// <param name="CreatedAt">When the account was created (UTC).</param>
public sealed record UserSummaryResponse(
    Guid Id,
    string Email,
    string FullName,
    string Role,
    string Status,
    DateTimeOffset? SuspendedUntil,
    bool EmailConfirmed,
    bool InvitationPending,
    DateTimeOffset? LastLoginAt,
    DateTimeOffset CreatedAt);

/// <summary>One account's details. Never contains a password, token, hash, security stamp or lockout counter.</summary>
/// <param name="Id">The account id.</param>
/// <param name="Email">The sign-in email address.</param>
/// <param name="FullName">The account's name.</param>
/// <param name="Role">The role name.</param>
/// <param name="Status">The stored status.</param>
/// <param name="StatusReason">The reason recorded with the current status, if any.</param>
/// <param name="StatusChangedAt">When the status last changed (UTC), if ever.</param>
/// <param name="SuspendedUntil">When a suspension ends (UTC), if set.</param>
/// <param name="EmailConfirmed">Whether the email address is confirmed.</param>
/// <param name="InvitationPending">The invitation has not been accepted yet.</param>
/// <param name="InvitationExpiresAt">When the current invitation link expires (UTC); <c>null</c> when there is no usable link.</param>
/// <param name="PreferredLanguage"><c>bn</c>, <c>en</c> or <c>null</c> (the platform default).</param>
/// <param name="LockedOutUntil">Until when sign-in is locked after failed attempts (UTC); <c>null</c> when not locked. Read-only.</param>
/// <param name="LastLoginAt">The last successful sign-in (UTC), if any.</param>
/// <param name="CreatedAt">When the account was created (UTC).</param>
/// <param name="CreatedBy">The account that created it (the inviter), if recorded.</param>
public sealed record UserDetailResponse(
    Guid Id,
    string Email,
    string FullName,
    string Role,
    string Status,
    string? StatusReason,
    DateTimeOffset? StatusChangedAt,
    DateTimeOffset? SuspendedUntil,
    bool EmailConfirmed,
    bool InvitationPending,
    DateTimeOffset? InvitationExpiresAt,
    string? PreferredLanguage,
    DateTimeOffset? LockedOutUntil,
    DateTimeOffset? LastLoginAt,
    DateTimeOffset CreatedAt,
    Guid? CreatedBy);

/// <summary>Body of <c>POST /api/v1/users/{id}/status</c>.</summary>
/// <param name="Status"><c>Active</c>, <c>Suspended</c>, <c>Blocked</c> or <c>Disabled</c>.</param>
/// <param name="Reason">Required (1–500 characters) for <c>Suspended</c>, <c>Blocked</c> and <c>Disabled</c>; ignored and cleared for <c>Active</c>.</param>
/// <param name="SuspendedUntil">Optional end of a suspension (UTC, in the future); only with <c>Suspended</c>.</param>
public sealed record ChangeUserStatusRequest(string Status, string? Reason, DateTimeOffset? SuspendedUntil);
