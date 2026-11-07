namespace LearningPlatform.Application.Common.Paging;

/// <summary>Paging limits of every list endpoint (backend-architecture §7.4).</summary>
public static class PagingLimits
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>Bounds the offset (page × size) a request can ask the database to skip.</summary>
    public const int MaxPage = 100_000;
}

/// <summary>One sort key: a whitelisted field and its direction.</summary>
public sealed record SortKey(string Field, bool Descending);

/// <summary>
/// Parses the <c>sort</c> query parameter: comma-separated fields, <c>-</c> prefix for descending
/// (backend-architecture §7.4). Fields are matched exactly against a per-endpoint whitelist; an unknown or
/// repeated field, or an empty segment, is invalid (400).
/// </summary>
public static class SortExpression
{
    public const int MaxKeys = 4;

    public static bool TryParse(string? sort, IReadOnlyCollection<string> allowed, out IReadOnlyList<SortKey> keys)
    {
        ArgumentNullException.ThrowIfNull(allowed);
        keys = [];
        if (sort is null)
        {
            return true;
        }

        var parsed = new List<SortKey>();
        foreach (var segment in sort.Split(','))
        {
            var descending = segment.StartsWith('-');
            var field = descending ? segment[1..] : segment;
            if (field.Length == 0
                || !allowed.Contains(field, StringComparer.Ordinal)
                || parsed.Any(key => key.Field == field))
            {
                return false;
            }

            parsed.Add(new SortKey(field, descending));
        }

        if (parsed.Count > MaxKeys)
        {
            return false;
        }

        keys = parsed;
        return true;
    }
}
