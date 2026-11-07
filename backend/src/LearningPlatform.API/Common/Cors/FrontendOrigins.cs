namespace LearningPlatform.API.Common.Cors;

/// <summary>
/// The configured frontend origins (<c>Cors:AllowedOrigins</c>), already validated as explicit
/// <c>scheme://host[:port]</c> values. Used by CORS and by the Origin/Referer check.
/// </summary>
public sealed class FrontendOrigins
{
    private readonly HashSet<string> _origins;

    public FrontendOrigins(IEnumerable<string> origins)
    {
        _origins = new HashSet<string>(origins.Select(origin => Normalize(origin)!), StringComparer.Ordinal);
    }

    /// <summary>
    /// Whether <paramref name="origin"/> (an <c>Origin</c> header value) is exactly one of the configured
    /// origins: same scheme, host and port. <c>null</c>, the literal <c>"null"</c> and anything with a
    /// path, query or user info never match.
    /// </summary>
    public bool IsAllowed(string? origin)
    {
        var normalized = Normalize(origin);
        return normalized is not null && _origins.Contains(normalized);
    }

    /// <summary>The origin of an absolute <c>Referer</c> URL, or <c>null</c> when it has none.</summary>
    public static string? OriginOf(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && IsHttp(uri) && string.IsNullOrEmpty(uri.UserInfo)
            ? $"{uri.Scheme}://{uri.Authority}"
            : null;

    private static string? Normalize(string? origin)
    {
        if (string.IsNullOrWhiteSpace(origin)
            || !Uri.TryCreate(origin.Trim(), UriKind.Absolute, out var uri)
            || !IsHttp(uri)
            || uri.AbsolutePath != "/"
            || origin.Trim().EndsWith('/')
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment)
            || !string.IsNullOrEmpty(uri.UserInfo))
        {
            return null;
        }

        // Uri lower-cases scheme and host and drops default ports, so equivalent spellings compare equal.
        return $"{uri.Scheme}://{uri.Authority}";
    }

    private static bool IsHttp(Uri uri) => uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
}
