using System.Security.Cryptography;
using System.Text;

namespace LearningPlatform.Infrastructure.Identity.Sessions;

/// <summary>
/// SHA-256 of an Identity security stamp (UTF-8), as stored in <c>identity.sessions.security_stamp_hash</c>.
/// The migration computes the same value in SQL: <c>sha256(convert_to(security_stamp, 'UTF8'))</c>.
/// The stamp itself is never stored twice, logged or returned.
/// </summary>
internal static class SecurityStampHash
{
    public static byte[] Compute(string securityStamp) => SHA256.HashData(Encoding.UTF8.GetBytes(securityStamp));

    /// <summary>Constant-time comparison of a stored hash with the hash of the current stamp.</summary>
    public static bool Matches(byte[] storedHash, string? currentStamp) =>
        currentStamp is not null && CryptographicOperations.FixedTimeEquals(storedHash, Compute(currentStamp));
}
