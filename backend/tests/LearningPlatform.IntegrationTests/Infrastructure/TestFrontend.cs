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
        factory is ILoopbackKestrelHost kestrel
            ? new HttpClient(new CsrfHandler { InnerHandler = new LoopbackProxyHandler(kestrel.LoopbackAddress) }) { BaseAddress = BaseAddress }
            : factory.CreateDefaultClient(BaseAddress, new CsrfHandler());

    /// <summary>
    /// A client of a <see cref="ILoopbackKestrelHost"/> WITHOUT the browser behavior (no <c>Origin</c>, no CSRF token): every
    /// header is the caller's. Requests go over a real loopback socket as from a TLS-terminating proxy.
    /// </summary>
    public static HttpClient CreateRawLoopbackClient(this ILoopbackKestrelHost kestrel) =>
        new(new LoopbackProxyHandler(kestrel.LoopbackAddress)) { BaseAddress = BaseAddress };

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

    /// <summary>
    /// Sends <c>https://localhost/...</c> requests to the Kestrel host's loopback port over plain HTTP with
    /// <c>X-Forwarded-Proto: https</c>, as the production TLS-terminating proxy does (loopback is a trusted proxy,
    /// <c>ForwardedHeadersSetup</c>), so <c>Secure</c> cookies and the CSRF checks behave as in production. Cookies are
    /// never stored and redirects never followed.
    /// </summary>
    private sealed class LoopbackProxyHandler(Uri loopback)
        : DelegatingHandler(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false })
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var original = request.RequestUri!;
            request.RequestUri = new UriBuilder(original) { Scheme = Uri.UriSchemeHttp, Host = loopback.Host, Port = loopback.Port }.Uri;
            request.Headers.Host = original.Authority;
            request.Headers.Remove("X-Forwarded-Proto");
            request.Headers.Add("X-Forwarded-Proto", Uri.UriSchemeHttps);
            return base.SendAsync(request, cancellationToken);
        }
    }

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

/// <summary>
/// A test host served by a real Kestrel server on a loopback port (L6.3: request-size limits and rate limits at the actual
/// HTTP boundary) instead of the in-memory test server. <see cref="TestFrontend.CreateBrowserClient"/> reaches it over a socket.
/// </summary>
public interface ILoopbackKestrelHost
{
    /// <summary>The server's bound <c>http://127.0.0.1:port</c> address (starts the server when needed).</summary>
    Uri LoopbackAddress { get; }
}
