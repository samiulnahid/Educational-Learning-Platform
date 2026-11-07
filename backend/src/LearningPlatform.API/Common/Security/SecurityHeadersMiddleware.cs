namespace LearningPlatform.API.Common.Security;

/// <summary>
/// The minimal security headers on every API response (S1.8; the full Content-Security-Policy comes with SZ-08).
/// The frontend sends the same set (frontend/next.config.ts).
/// <list type="bullet">
/// <item><c>Content-Security-Policy: frame-ancestors 'none'</c> and <c>X-Frame-Options: DENY</c>: no page may frame a
/// response (clickjacking).</item>
/// <item><c>X-Content-Type-Options: nosniff</c>: browsers never guess a different content type.</item>
/// <item><c>Referrer-Policy: strict-origin-when-cross-origin</c>: no path or query leaves for another origin, and
/// browsers keep sending a real <c>Origin</c> on state-changing requests (<c>no-referrer</c> would make same-origin
/// POSTs send <c>Origin: null</c>, which the Origin check rejects).</item>
/// </list>
/// Added when the response starts, so error responses (whose headers the exception handler clears) carry them too.
/// A header that is already set is left alone, so nothing is duplicated.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public static readonly IReadOnlyList<KeyValuePair<string, string>> Headers =
    [
        new("Content-Security-Policy", "frame-ancestors 'none'"),
        new("X-Frame-Options", "DENY"),
        new("X-Content-Type-Options", "nosniff"),
        new("Referrer-Policy", "strict-origin-when-cross-origin"),
    ];

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(static state =>
        {
            var headers = ((HttpResponse)state).Headers;
            foreach (var (name, value) in Headers)
            {
                if (!headers.ContainsKey(name))
                {
                    headers[name] = value;
                }
            }

            return Task.CompletedTask;
        }, context.Response);

        return next(context);
    }
}
