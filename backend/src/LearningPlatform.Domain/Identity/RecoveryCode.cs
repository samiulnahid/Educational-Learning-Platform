using LearningPlatform.Domain.Common;

namespace LearningPlatform.Domain.Identity;

/// <summary>
/// One of a SuperAdmin's 10 one-time recovery codes (security-zone §2d, S2.5-7, §6). Only the SHA-256 of the
/// normalized code is stored; the code itself is shown once. A code works at most once: consumption is an atomic
/// conditional update in the persistence layer (S2.5-10). Regeneration removes every earlier code (S2.5-8).
/// </summary>
public sealed class RecoveryCode : Entity
{
    private RecoveryCode()
    {
    }

    public RecoveryCode(Guid userId, byte[] codeHash, DateTimeOffset createdAt)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A recovery code belongs to a user.", nameof(userId));
        }

        UserId = userId;
        CodeHash = TokenHash.Validate(codeHash, nameof(codeHash));
        CreatedAt = createdAt;
    }

    public Guid UserId { get; private set; }

    public byte[] CodeHash { get; private set; } = null!;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? ConsumedAt { get; private set; }
}
