using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Infrastructure.Identity.TwoFactor;

/// <summary>
/// RFC 6238 TOTP with the approved parameters (security-zone §2d, S2.5-4): HMAC-SHA-1, 6 digits, 30-second period, and a
/// fixed window of exactly one time step on either side. Our own implementation, not Identity's authenticator provider:
/// that one accepts ±2 steps and reads the system clock, while this uses the injected <see cref="TimeProvider"/> and
/// reports the matched step for replay protection (S2.5-5). Comparisons are constant-time.
/// </summary>
internal static class Totp
{
    private static readonly int Modulo = (int)Math.Pow(10, TwoFactorPolicy.CodeDigits);

    /// <summary>The time step of <paramref name="at"/> (Unix seconds / 30).</summary>
    public static long TimeStepOf(DateTimeOffset at) => at.ToUnixTimeSeconds() / TwoFactorPolicy.PeriodSeconds;

    /// <summary>The 6-digit code of <paramref name="secret"/> for one time step (RFC 4226 dynamic truncation).</summary>
    public static string CodeFor(ReadOnlySpan<byte> secret, long timeStep)
    {
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, timeStep);
        Span<byte> hash = stackalloc byte[HMACSHA1.HashSizeInBytes];
        HMACSHA1.HashData(secret, counter, hash);

        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % Modulo).ToString(new string('0', TwoFactorPolicy.CodeDigits), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The time step whose code equals <paramref name="code"/>, checking the current step and exactly one step on either
    /// side (S2.5-4), or <c>null</c>. Every candidate is computed and compared, so the time does not reveal which matched.
    /// A malformed code (after removing spaces, not exactly 6 ASCII digits) never matches.
    /// </summary>
    public static long? Match(ReadOnlySpan<byte> secret, string? code, DateTimeOffset now)
    {
        var normalized = Normalize(code);
        if (normalized is null)
        {
            return null;
        }

        var presented = Encoding.ASCII.GetBytes(normalized);
        var current = TimeStepOf(now);
        long? matched = null;
        for (var step = current - TwoFactorPolicy.AllowedSkewSteps; step <= current + TwoFactorPolicy.AllowedSkewSteps; step++)
        {
            if (CryptographicOperations.FixedTimeEquals(presented, Encoding.ASCII.GetBytes(CodeFor(secret, step))))
            {
                // The newest matching step wins (a code can only match one step in practice).
                matched = step;
            }
        }

        return matched;
    }

    /// <summary>Spaces removed; <c>null</c> unless exactly <see cref="TwoFactorPolicy.CodeDigits"/> ASCII digits remain.</summary>
    internal static string? Normalize(string? code)
    {
        if (code is null)
        {
            return null;
        }

        var compact = code.Replace(" ", string.Empty, StringComparison.Ordinal);
        return compact.Length == TwoFactorPolicy.CodeDigits && compact.All(char.IsAsciiDigit) ? compact : null;
    }
}

/// <summary>RFC 4648 base32 (upper case, no padding), the format authenticator apps expect for the secret.</summary>
internal static class Base32
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string Encode(ReadOnlySpan<byte> data)
    {
        var builder = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = 0, bits = 0;
        foreach (var value in data)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                builder.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }

        if (bits > 0)
        {
            builder.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        }

        return builder.ToString();
    }

    /// <summary>Decodes upper-case base32 without padding; <c>null</c> for any other character.</summary>
    public static byte[]? Decode(string text)
    {
        var output = new List<byte>(text.Length * 5 / 8);
        int buffer = 0, bits = 0;
        foreach (var c in text)
        {
            var index = Alphabet.IndexOf(c, StringComparison.Ordinal);
            if (index < 0)
            {
                return null;
            }

            buffer = (buffer << 5) | index;
            bits += 5;
            if (bits >= 8)
            {
                output.Add((byte)((buffer >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }

        return output.ToArray();
    }
}

/// <summary>
/// Recovery codes (S2.5-7): 16 random base32 characters (80 bits) shown as four groups, <c>ABCD-EFGH-IJKL-MNOP</c>.
/// Users may type them in any case, with or without hyphens and spaces; only the SHA-256 of the normalized form is
/// stored (80 random bits are far beyond offline guessing, so no slow hash is needed).
/// </summary>
internal static class RecoveryCodeFormat
{
    public const int Characters = 16;

    public static string Create()
    {
        var raw = Base32.Encode(RandomNumberGenerator.GetBytes(Characters * 5 / 8));
        return string.Join('-', raw.Chunk(4).Select(chunk => new string(chunk)));
    }

    /// <summary>Upper case without hyphens and spaces; <c>null</c> unless exactly 16 base32 characters remain.</summary>
    public static string? Normalize(string? code)
    {
        if (code is null)
        {
            return null;
        }

        var compact = new string(code.Where(c => c is not ('-' or ' ')).ToArray()).ToUpperInvariant();
        return compact.Length == Characters && Base32.Decode(compact) is not null ? compact : null;
    }

    public static byte[] HashOf(string normalized) => SHA256.HashData(Encoding.ASCII.GetBytes(normalized));
}
