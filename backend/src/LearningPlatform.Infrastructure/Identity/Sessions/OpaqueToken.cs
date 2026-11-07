using System.Buffers.Text;
using System.Security.Cryptography;

namespace LearningPlatform.Infrastructure.Identity.Sessions;

/// <summary>
/// Opaque one-time token values (refresh tokens, security-zone §5.3; account tokens, §5.4): 256 random
/// bits, sent as base64url (43 characters, no padding). Only the SHA-256 of the 32 random bytes is stored.
/// </summary>
internal static class OpaqueToken
{
    public const int ByteLength = 32;

    public static (string Value, byte[] Hash) Create()
    {
        var bytes = RandomNumberGenerator.GetBytes(ByteLength);
        try
        {
            return (Base64Url.EncodeToString(bytes), SHA256.HashData(bytes));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <summary>The stored hash for a presented value, or <c>null</c> when it is not a well-formed token.</summary>
    public static byte[]? HashOf(string? value)
    {
        // 32 bytes are exactly 43 base64url characters (no padding). Anything else is not one of our tokens.
        if (value is not { Length: EncodedLength } || !value.All(IsBase64UrlChar))
        {
            return null;
        }

        var bytes = new byte[ByteLength + 2];
        try
        {
            if (!Base64Url.TryDecodeFromChars(value, bytes, out var written) || written != ByteLength)
            {
                return null;
            }

            return SHA256.HashData(bytes.AsSpan(0, written));
        }
        catch (FormatException)
        {
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private const int EncodedLength = 43;

    private static bool IsBase64UrlChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_';
}
