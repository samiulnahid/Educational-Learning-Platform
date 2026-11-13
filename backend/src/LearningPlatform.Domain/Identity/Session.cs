using LearningPlatform.Domain.Common;

namespace LearningPlatform.Domain.Identity;

/// <summary>
/// A signed-in session (security-zone §5.3). Its id is the <c>sid</c> claim of the access token, and
/// its refresh tokens form one token family. Every authenticated request checks that the session is
/// still active, so revocation takes effect immediately.
/// </summary>
public sealed class Session : Entity
{
    public const int IpAddressMaxLength = 45;
    public const int UserAgentMaxLength = 512;
    public const int RevokedReasonMaxLength = 50;

    private Session()
    {
    }

    /// <param name="securityStampHash">
    /// SHA-256 of the user's security stamp at sign-in. A later stamp change (password, role or
    /// status change) makes the session invalid on its next use (approved decision D-1).
    /// </param>
    /// <param name="mfaVerified">
    /// The second factor was verified for this session (S2.5). Required for every SuperAdmin session (S2.5-1);
    /// set only by a completed two-factor sign-in, or carried over to a replacement session of the same user.
    /// </param>
    public Session(
        Guid userId,
        byte[] securityStampHash,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt,
        string? ipAddress,
        string? userAgent,
        bool mfaVerified = false)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A session belongs to a user.", nameof(userId));
        }

        if (expiresAt <= createdAt)
        {
            throw new ArgumentException("A session must expire after it is created.", nameof(expiresAt));
        }

        UserId = userId;
        SecurityStampHash = TokenHash.Validate(securityStampHash, nameof(securityStampHash));
        CreatedAt = createdAt;
        LastSeenAt = createdAt;
        ExpiresAt = expiresAt;
        IpAddress = Truncate(ipAddress, IpAddressMaxLength);
        UserAgent = Truncate(userAgent, UserAgentMaxLength);
        MfaVerified = mfaVerified;
    }

    public Guid UserId { get; private set; }

    /// <summary>SHA-256 of the user's security stamp when the session was created. Never replaced.</summary>
    public byte[] SecurityStampHash { get; private set; } = null!;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset LastSeenAt { get; private set; }

    /// <summary>
    /// Sliding expiry: it follows the newest refresh token (14 days, renewed by every successful
    /// refresh). There is no separate absolute maximum lifetime in S1.
    /// </summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public string? RevokedReason { get; private set; }

    public string? IpAddress { get; private set; }

    public string? UserAgent { get; private set; }

    /// <summary>Whether the second factor was verified for this session (SZ-08).</summary>
    public bool MfaVerified { get; private set; }

    /// <summary>Not revoked and not expired at <paramref name="now"/>.</summary>
    public bool IsActiveAt(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;

    /// <summary>
    /// Revokes the session; its access and refresh tokens stop working on their next use. A session is
    /// revoked once: revoking it again keeps the first time and reason and returns <c>false</c>.
    /// </summary>
    public bool Revoke(DateTimeOffset at, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > RevokedReasonMaxLength)
        {
            throw new ArgumentException($"A revocation reason of at most {RevokedReasonMaxLength} characters is required.", nameof(reason));
        }

        if (RevokedAt is not null)
        {
            return false;
        }

        RevokedAt = at;
        RevokedReason = reason;
        return true;
    }

    /// <summary>
    /// A successful refresh (sliding lifetime, D15): the session now expires at <paramref name="expiresAt"/>
    /// and was last seen at <paramref name="at"/>. Only an active session can be extended.
    /// </summary>
    public void Extend(DateTimeOffset expiresAt, DateTimeOffset at)
    {
        if (!IsActiveAt(at))
        {
            throw new InvalidOperationException("Only an active session can be extended.");
        }

        if (expiresAt <= at)
        {
            throw new ArgumentException("The new expiry must be in the future.", nameof(expiresAt));
        }

        ExpiresAt = expiresAt;
        LastSeenAt = at;
    }

    private static string? Truncate(string? value, int maxLength) =>
        string.IsNullOrEmpty(value) || value.Length <= maxLength ? value : value[..maxLength];
}
