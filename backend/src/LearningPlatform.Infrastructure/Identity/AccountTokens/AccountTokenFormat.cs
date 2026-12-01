using System.Security.Cryptography;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Infrastructure.Identity.Sessions;

namespace LearningPlatform.Infrastructure.Identity.AccountTokens;

/// <summary>
/// <see cref="IAccountTokenFormat"/> by the same check Identity applies to every presented token
/// (<see cref="OpaqueToken.HashOf"/>), so the format has one definition. Only the yes/no answer leaves this class: the
/// hash it computes is cleared before returning, on every path.
/// </summary>
internal sealed class AccountTokenFormat : IAccountTokenFormat
{
    public bool IsWellFormed(string? token)
    {
        byte[]? hash = null;
        try
        {
            hash = OpaqueToken.HashOf(token);
            return hash is not null;
        }
        finally
        {
            if (hash is not null)
            {
                CryptographicOperations.ZeroMemory(hash);
            }
        }
    }
}
