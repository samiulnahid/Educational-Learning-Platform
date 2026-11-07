namespace LearningPlatform.Contracts.Identity;

/// <summary>
/// One of the signed-in user's active sessions (<c>GET /api/v1/me/sessions</c>, S1.6a). Only these fields:
/// never a security stamp, token, token hash, refresh-token record or second-factor state.
/// </summary>
/// <param name="Id">The session id (the access token's <c>sid</c>).</param>
/// <param name="CreatedAt">When the session was signed in (UTC).</param>
/// <param name="LastSeenAt">The last sign-in or refresh of this session (UTC); not updated on every request.</param>
/// <param name="ExpiresAt">When the session ends unless refreshed again (UTC, sliding 14 days).</param>
/// <param name="IpAddress">The client address at sign-in, shown in full to its owner.</param>
/// <param name="UserAgent">The browser's user agent at sign-in (at most 512 characters, as received).</param>
/// <param name="IsCurrent">Whether this is the session of the request.</param>
public sealed record SessionResponse(
    Guid Id,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastSeenAt,
    DateTimeOffset ExpiresAt,
    string? IpAddress,
    string? UserAgent,
    bool IsCurrent);

/// <summary>Body of <c>PUT /api/v1/me/password</c> (S1.6c).</summary>
/// <param name="CurrentPassword">The account's current password.</param>
/// <param name="NewPassword">The new password; checked against the password policy.</param>
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

/// <summary>How many sessions a bulk revocation ended.</summary>
/// <param name="RevokedSessions">The number of sessions revoked (0 when there was nothing to revoke).</param>
public sealed record RevokedSessionsResponse(int RevokedSessions);
