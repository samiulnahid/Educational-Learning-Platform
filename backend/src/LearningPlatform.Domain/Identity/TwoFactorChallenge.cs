using LearningPlatform.Domain.Common;

namespace LearningPlatform.Domain.Identity;

/// <summary>
/// The intermediate state between a correct password and a completed second factor (security-zone §2d, S2.5-3). It is
/// not a session and grants nothing but its own purpose. Only the SHA-256 of its opaque value is stored; it expires
/// 5 minutes after the password check, is consumed atomically on every use (a still unfinished flow receives a fresh
/// value with the same expiry), and is bound to the user's security stamp at issue time.
/// </summary>
public sealed class TwoFactorChallenge : Entity
{
    /// <summary>Upper bound of the Data Protection payload of a pending secret.</summary>
    public const int PendingSecretMaxLength = 1024;

    private TwoFactorChallenge()
    {
    }

    /// <param name="pendingSecret">
    /// For <see cref="TwoFactorChallengePurpose.Setup"/> after the setup step: the new TOTP secret, already encrypted
    /// with Data Protection. Never plain text.
    /// </param>
    public TwoFactorChallenge(
        Guid userId,
        TwoFactorChallengePurpose purpose,
        byte[] tokenHash,
        byte[] securityStampHash,
        string? pendingSecret,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A challenge belongs to a user.", nameof(userId));
        }

        if (expiresAt <= createdAt)
        {
            throw new ArgumentException("A challenge must expire after it is created.", nameof(expiresAt));
        }

        if (expiresAt - createdAt > TwoFactorPolicy.ChallengeLifetime)
        {
            throw new ArgumentException("A challenge lives at most the approved lifetime.", nameof(expiresAt));
        }

        if (pendingSecret is not null && (purpose != TwoFactorChallengePurpose.Setup || pendingSecret.Length is 0 or > PendingSecretMaxLength))
        {
            throw new ArgumentException("Only a setup challenge carries a (protected) pending secret.", nameof(pendingSecret));
        }

        UserId = userId;
        Purpose = purpose;
        TokenHash = Identity.TokenHash.Validate(tokenHash, nameof(tokenHash));
        SecurityStampHash = Identity.TokenHash.Validate(securityStampHash, nameof(securityStampHash));
        PendingSecret = pendingSecret;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid UserId { get; private set; }

    public TwoFactorChallengePurpose Purpose { get; private set; }

    public byte[] TokenHash { get; private set; } = null!;

    /// <summary>SHA-256 of the user's security stamp when the password was verified.</summary>
    public byte[] SecurityStampHash { get; private set; } = null!;

    /// <summary>The Data Protection payload of the TOTP secret being enrolled, or <c>null</c>.</summary>
    public string? PendingSecret { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? ConsumedAt { get; private set; }
}
