using System.Security.Cryptography;

namespace LearningPlatform.Domain.Common;

/// <summary>
/// Generates RFC 9562 UUID version 7 values (48-bit Unix millisecond timestamp + random bits).
/// Time-ordered IDs keep PostgreSQL B-tree inserts sequential.
/// </summary>
/// <remarks>
/// .NET 9+ provides <c>Guid.CreateVersion7()</c>; replace this type with it when the solution
/// moves to a newer LTS target framework.
/// </remarks>
public static class SequentialGuid
{
    public static Guid NewGuid() => NewGuid(DateTimeOffset.UtcNow);

    public static Guid NewGuid(DateTimeOffset timestamp)
    {
        var unixMs = timestamp.ToUnixTimeMilliseconds();

        Span<byte> random = stackalloc byte[10];
        RandomNumberGenerator.Fill(random);

        // The (int, short, short, byte[]) constructor maps to the canonical string order,
        // which is also the big-endian byte order Npgsql writes to PostgreSQL.
        var timeHigh = (int)(unixMs >> 16);
        var timeLow = (short)(unixMs & 0xFFFF);
        var versionAndRandA = (short)(0x7000 | ((random[0] << 8 | random[1]) & 0x0FFF));

        var tail = new byte[8];
        random[2..].CopyTo(tail);
        tail[0] = (byte)(0x80 | (tail[0] & 0x3F)); // RFC 4122 variant

        return new Guid(timeHigh, timeLow, versionAndRandA, tail);
    }
}
