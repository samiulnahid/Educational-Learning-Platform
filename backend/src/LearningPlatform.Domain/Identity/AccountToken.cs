using LearningPlatform.Domain.Common;

namespace LearningPlatform.Domain.Identity;

/// <summary>
/// A one-time token for password reset, email verification or an invitation (security-zone §5.4).
/// Only its SHA-256 hash is stored. It works at most once: consumption is an atomic conditional
/// update in the persistence layer.
/// </summary>
public sealed class AccountToken : Entity
{
    private AccountToken()
    {
    }

    public AccountToken(
        Guid userId,
        AccountTokenPurpose purpose,
        byte[] tokenHash,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A token belongs to a user.", nameof(userId));
        }

        if (expiresAt <= createdAt)
        {
            throw new ArgumentException("A token must expire after it is created.", nameof(expiresAt));
        }

        UserId = userId;
        Purpose = purpose;
        TokenHash = Identity.TokenHash.Validate(tokenHash, nameof(tokenHash));
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid UserId { get; private set; }

    public AccountTokenPurpose Purpose { get; private set; }

    public byte[] TokenHash { get; private set; } = null!;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? ConsumedAt { get; private set; }
}
