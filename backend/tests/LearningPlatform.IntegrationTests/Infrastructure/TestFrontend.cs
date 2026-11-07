using System.Net.Http.Json;
using LearningPlatform.API.Common.Security.Csrf;
using LearningPlatform.Contracts.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Net.Http.Headers;

namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>
/// Behaves like the frontend in tests: the allowed origin, and the anti-forgery token on every
/// state-changing request (security-zone §5.2).
/// </summary>
public static class TestFrontend
{
    /// <summary>The frontend origin every test host allows (<c>Cors:AllowedOrigins:0</c>).</summary>
    public const string Origin = "https://frontend.test";

    public const string CsrfPath = "/api/v1/auth/csrf";

    /// <summary>
    /// HTTPS, as in production: outside Development the security cookies are <c>Secure</c>, and
    /// Antiforgery refuses to issue a <c>Secure</c> cookie on a plain-HTTP request.
    /// </summary>
    public static readonly Uri BaseAddress = new("https://localhost");

    /// <summary>
    /// A client that adds <c>Origin</c>, the antiforgery cookie and <c>X-CSRF-TOKEN</c> to every
    /// state-changing request that does not set them itself. Cookies are never stored between requests.
    /// </summary>
    public static HttpClient CreateBrowserClient(this WebApplicationFactory<Program> factory) =>
        factory.CreateDefaultClient(BaseAddress, new CsrfHandler());

    /// <summary>The antiforgery cookie (<c>lp_csrf=…</c>) and request token, fetched with optional extra cookies.</summary>
    public static async Task<CsrfTokens> FetchCsrfAsync(HttpMessageInvoker client, string? cookieHeader = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(BaseAddress, CsrfPath));
        if (!string.IsNullOrEmpty(cookieHeader))
        {
            request.Headers.Add(HeaderNames.Cookie, cookieHeader);
        }

        using var response = await client.SendAsync(request, CancellationToken.None);
        response.EnsureSuccessStatusCode();
        var setCookie = response.Headers.GetValues(HeaderNames.SetCookie)
            .Single(value => value.StartsWith(CsrfSetup.CookieName + "=", StringComparison.Ordinal));
        var body = await response.Content.ReadFromJsonAsync<CsrfTokenResponse>();
        return new CsrfTokens(setCookie.Split(';')[0], body!.Token, setCookie);
    }

    /// <param name="Cookie">The <c>lp_csrf=value</c> pair to send back.</param>
    /// <param name="RequestToken">The value for <c>X-CSRF-TOKEN</c>.</param>
    /// <param name="SetCookieHeader">The full <c>Set-Cookie</c> header, for attribute checks.</param>
    public sealed record CsrfTokens(string Cookie, string RequestToken, string SetCookieHeader);

    private sealed class CsrfHandler : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (SecurityProblemMethods.IsStateChanging(request.Method) && !request.Headers.Contains(CsrfSetup.HeaderName))
            {
                var existingCookies = request.Headers.TryGetValues(HeaderNames.Cookie, out var values) ? string.Join("; ", values) : null;
                var tokens = await FetchCsrfAsync(new HttpMessageInvoker(InnerHandler!, disposeHandler: false), existingCookies);

                request.Headers.Remove(HeaderNames.Cookie);
                request.Headers.Add(HeaderNames.Cookie, string.IsNullOrEmpty(existingCookies) ? tokens.Cookie : $"{existingCookies}; {tokens.Cookie}");
                request.Headers.Add(CsrfSetup.HeaderName, tokens.RequestToken);
                if (!request.Headers.Contains(HeaderNames.Origin))
                {
                    request.Headers.Add(HeaderNames.Origin, Origin);
                }
            }

            return await base.SendAsync(request, cancellationToken);
        }
    }

    private static class SecurityProblemMethods
    {
        public static bool IsStateChanging(HttpMethod method) =>
            method != HttpMethod.Get && method != HttpMethod.Head && method != HttpMethod.Options && method != HttpMethod.Trace;
    }
}
