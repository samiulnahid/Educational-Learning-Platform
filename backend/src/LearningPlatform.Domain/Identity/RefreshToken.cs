using LearningPlatform.Domain.Common;

namespace LearningPlatform.Domain.Identity;

/// <summary>
/// One refresh token of a session's token family (security-zone §5.3). Only its SHA-256 hash is
/// stored. Rotation consumes it atomically and links the new token through
/// <see cref="ReplacedById"/>; presenting a consumed token outside the grace window revokes the
/// whole session.
/// </summary>
public sealed class RefreshToken : Entity
{
    private RefreshToken()
    {
    }

    public RefreshToken(Guid sessionId, byte[] tokenHash, DateTimeOffset createdAt, DateTimeOffset expiresAt)
    {
        if (sessionId == Guid.Empty)
        {
            throw new ArgumentException("A refresh token belongs to a session.", nameof(sessionId));
        }

        if (expiresAt <= createdAt)
        {
            throw new ArgumentException("A refresh token must expire after it is created.", nameof(expiresAt));
        }

        SessionId = sessionId;
        TokenHash = Identity.TokenHash.Validate(tokenHash, nameof(tokenHash));
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid SessionId { get; private set; }

    public byte[] TokenHash { get; private set; } = null!;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? ConsumedAt { get; private set; }

    /// <summary>The token issued when this one was consumed by a successful refresh.</summary>
    public Guid? ReplacedById { get; private set; }

    /// <summary>Links this (consumed) token to the token that replaced it. A token is replaced once.</summary>
    public void MarkReplacedBy(Guid replacementId)
    {
        if (replacementId == Guid.Empty || replacementId == Id)
        {
            throw new ArgumentException("A token is replaced by another token.", nameof(replacementId));
        }

        if (ReplacedById is not null)
        {
            throw new InvalidOperationException("The token was already replaced.");
        }

        ReplacedById = replacementId;
    }
}
