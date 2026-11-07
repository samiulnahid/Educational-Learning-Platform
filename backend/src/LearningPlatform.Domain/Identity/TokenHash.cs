namespace LearningPlatform.Domain.Identity;

/// <summary>
/// Security tokens (refresh tokens, one-time account tokens) are stored only as SHA-256 hashes,
/// never in plain form (security-zone §5.3, §5.4).
/// </summary>
public static class TokenHash
{
    /// <summary>Length of a SHA-256 hash in bytes.</summary>
    public const int Length = 32;

    internal static byte[] Validate(byte[] hash, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(hash, parameterName);
        if (hash.Length != Length)
        {
            throw new ArgumentException($"A token hash must be {Length} bytes (SHA-256).", parameterName);
        }

        return hash.ToArray();
    }
}
