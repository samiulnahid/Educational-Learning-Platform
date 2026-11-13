namespace LearningPlatform.API.Common.Security;

/// <summary>
/// The security headers on every API response (S1.8, completed in S2.7 step 1; security-zone §5.12). The API only
/// answers JSON (and, in Development only, the Swagger UI), so its policy is the strictest one:
/// <list type="bullet">
/// <item><c>Content-Security-Policy: default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'</c>:
/// a response rendered as a document can load, run, frame or submit nothing.</item>
/// <item><c>X-Frame-Options: DENY</c>: no framing, for browsers without <c>frame-ancestors</c>.</item>
/// <item><c>X-Content-Type-Options: nosniff</c>: browsers never guess a different content type.</item>
/// <item><c>Referrer-Policy: strict-origin-when-cross-origin</c>: no path or query leaves for another origin, and
/// browsers keep sending a real <c>Origin</c> on state-changing requests (<c>no-referrer</c> would make same-origin
/// POSTs send <c>Origin: null</c>, which the Origin check rejects).</item>
/// <item><c>Permissions-Policy: camera=(), microphone=(), geolocation=(), usb=()</c> (owner decision D5).</item>
/// <item><c>Cross-Origin-Resource-Policy: same-site</c> (approved 2026-11-13): other sites cannot embed API responses as
/// <c>no-cors</c> resources. The frontend's credentialed CORS requests are not subject to it, and the frontend and API
/// are the same site (one host in production, <c>localhost</c> ports locally). If they ever move to different sites,
/// this policy must be reassessed (security-zone §5.12).</item>
/// <item><c>Cache-Control: no-store</c> by default (D7), so responses produced before a controller action (the
/// authentication challenge, Origin/CSRF/authorization refusals, automatic validation errors, rate limiting, 404,
/// 500) are never stored either. A response that already set <c>Cache-Control</c> keeps its own value.</item>
/// </list>
/// Added when the response starts, so error responses (whose headers the exception handler clears) carry them too.
/// A header that is already set is left alone, so nothing is duplicated. HSTS is added by <c>UseHsts</c> (outside
/// Development, HTTPS only; options in <c>ServiceCollectionExtensions.AddApiServices</c>).
/// <para>
/// Swagger UI (Development only, D6): when the host is Development and Swagger is enabled, responses under
/// <c>/swagger</c> get <see cref="SwaggerUiContentSecurityPolicy"/> instead, which allows the UI's own same-origin
/// scripts and styles. Every other environment keeps the strict policy for every path, even if Swagger is enabled.
/// </para>
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next, SecurityHeadersOptions options)
{
    /// <summary>The API's Content-Security-Policy (S2.7).</summary>
    public const string ContentSecurityPolicy =
        "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";

    /// <summary>
    /// The Development-only policy for Swagger UI (Swashbuckle 10.3.1): its <c>index.html</c> loads only same-origin
    /// scripts and stylesheets (no inline script); the UI applies inline styles and uses <c>data:</c> images; it
    /// fetches the OpenAPI document from the same origin. Framing, base and form targets stay forbidden.
    /// </summary>
    public const string SwaggerUiContentSecurityPolicy =
        "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; "
        + "connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";

    /// <summary>The path prefix of Swagger UI and the OpenAPI document (Swashbuckle's default route prefix).</summary>
    public static readonly PathString SwaggerPath = new("/swagger");

    /// <summary>Every header this middleware adds, in order, with the API policy.</summary>
    public static readonly IReadOnlyList<KeyValuePair<string, string>> Headers =
    [
        new("Content-Security-Policy", ContentSecurityPolicy),
        new("X-Frame-Options", "DENY"),
        new("X-Content-Type-Options", "nosniff"),
        new("Referrer-Policy", "strict-origin-when-cross-origin"),
        new("Permissions-Policy", "camera=(), microphone=(), geolocation=(), usb=()"),
        new("Cross-Origin-Resource-Policy", "same-site"),
        new("Cache-Control", "no-store"),
    ];

    public Task InvokeAsync(HttpContext context)
    {
        var swaggerUi = options.SwaggerUiException && context.Request.Path.StartsWithSegments(SwaggerPath);
        context.Response.OnStarting(static state =>
        {
            var (response, swagger) = ((HttpResponse, bool))state;
            var headers = response.Headers;
            foreach (var (name, value) in Headers)
            {
                if (!headers.ContainsKey(name))
                {
                    headers[name] = swagger && name == "Content-Security-Policy" ? SwaggerUiContentSecurityPolicy : value;
                }
            }

            return Task.CompletedTask;
        }, (context.Response, swaggerUi));

        return next(context);
    }
}

/// <param name="SwaggerUiException">
/// <c>true</c> only when the host is Development and Swagger is enabled (owner decision D6).
/// </param>
public sealed record SecurityHeadersOptions(bool SwaggerUiException);
