using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LearningPlatform.Application.Audit.AuditLogs;

/// <summary>
/// The content of an audit cursor (S2.3, decision D4): the last position of the previous page, a fingerprint of the
/// filters it belongs to, and when it was issued. The serialized payload is integrity-protected by
/// <see cref="IAuditCursorProtector"/>; this type only defines and checks its content.
/// </summary>
public sealed record AuditLogCursor(AuditLogPosition Position, string Fingerprint, DateTimeOffset IssuedAt)
{
    /// <summary>How long a cursor stays valid: long enough to page through, short enough not to live on.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    /// <summary>Tolerance for a cursor issued "in the future" (several API instances' clocks).</summary>
    public static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(5);

    private const int Version = 1;

    /// <summary>
    /// A fingerprint of every filter (not the page size): a cursor is accepted only with exactly the filters it
    /// was issued for.
    /// </summary>
    public static string FingerprintOf(AuditLogFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var canonical = string.Join(
            '\n',
            "v1",
            filter.Action ?? string.Empty,
            filter.Outcome?.ToString() ?? string.Empty,
            filter.ActorUserId?.ToString("D") ?? string.Empty,
            filter.EntityType ?? string.Empty,
            filter.EntityId ?? string.Empty,
            filter.From?.UtcTicks.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            filter.To?.UtcTicks.ToString(CultureInfo.InvariantCulture) ?? string.Empty);
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)).AsSpan(0, 16));
    }

    public string Serialize() => JsonSerializer.Serialize(new Payload(
        Version,
        Position.OccurredAt.UtcTicks,
        Position.Id,
        Fingerprint,
        IssuedAt.ToUnixTimeSeconds()));

    /// <summary>The cursor in a payload, or <c>false</c> when it is not a cursor of the current version.</summary>
    public static bool TryParse(string payload, [NotNullWhen(true)] out AuditLogCursor? cursor)
    {
        cursor = null;
        try
        {
            var data = JsonSerializer.Deserialize<Payload>(payload);
            if (data is null || data.V != Version || data.I == Guid.Empty || string.IsNullOrEmpty(data.F)
                || data.T < DateTimeOffset.MinValue.UtcTicks || data.T > DateTimeOffset.MaxValue.UtcTicks)
            {
                return false;
            }

            cursor = new AuditLogCursor(
                new AuditLogPosition(new DateTimeOffset(data.T, TimeSpan.Zero), data.I),
                data.F,
                DateTimeOffset.FromUnixTimeSeconds(data.S));
            return true;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Whether the cursor belongs to these filters and is within its lifetime at <paramref name="now"/>.</summary>
    public bool IsValidFor(string fingerprint, DateTimeOffset now) =>
        string.Equals(Fingerprint, fingerprint, StringComparison.Ordinal)
        && IssuedAt <= now + ClockSkew
        && now - IssuedAt <= Lifetime;

    private sealed record Payload(
        [property: JsonPropertyName("v")] int V,
        [property: JsonPropertyName("t")] long T,
        [property: JsonPropertyName("i")] Guid I,
        [property: JsonPropertyName("f")] string F,
        [property: JsonPropertyName("s")] long S);
}
