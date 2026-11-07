using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace LearningPlatform.API.Common.Security.Authentication;

/// <summary>
/// The HMAC-SHA256 keys from <see cref="JwtOptions"/> (decision S1-B). New tokens are signed with
/// <see cref="Current"/>; <see cref="ValidationKeys"/> also contains the previous keys of a rotation.
/// Each key's <c>kid</c> is derived from the key itself (first 8 bytes of its SHA-256, in hex), so no
/// separate key id has to be configured and a token's <c>kid</c> selects exactly one key.
/// </summary>
public sealed class JwtSigningKeys
{
    public JwtSigningKeys(IOptions<JwtOptions> options)
    {
        var settings = options.Value; // validated: throws OptionsValidationException when invalid
        Current = CreateKey(settings.SigningKey);
        ValidationKeys = [Current, .. settings.PreviousSigningKeys.Select(CreateKey).Where(key => key.KeyId != Current.KeyId)];
    }

    public SymmetricSecurityKey Current { get; }

    public IReadOnlyList<SecurityKey> ValidationKeys { get; }

    public static string KeyIdFor(byte[] key) => Convert.ToHexStringLower(SHA256.HashData(key).AsSpan(0, 8));

    private static SymmetricSecurityKey CreateKey(string? base64)
    {
        if (!JwtOptionsValidator.TryDecodeKey(base64, out var bytes))
        {
            throw new InvalidOperationException("A configured JWT signing key is invalid.");
        }

        return new SymmetricSecurityKey(bytes) { KeyId = KeyIdFor(bytes) };
    }
}
