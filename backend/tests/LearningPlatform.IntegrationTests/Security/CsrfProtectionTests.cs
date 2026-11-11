using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.API.Common.Security.Csrf;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Test-only endpoints for every HTTP method, anonymous and protected.</summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/test-csrf")]
public sealed class CsrfProbeController(ICurrentUser currentUser) : ApiControllerBase
{
    [HttpGet("anonymous")]
    [AllowAnonymous]
    public IActionResult Read() => Ok();

    [HttpPost("anonymous")]
    [HttpPut("anonymous")]
    [HttpPatch("anonymous")]
    [HttpDelete("anonymous")]
    [AllowAnonymous]
    public IActionResult Change() => NoContent();

    [HttpPost("body")]
    [AllowAnonymous]
    public IActionResult WithBody(CsrfProbeBody body) => Ok(body);

    [HttpPost("protected")]
    public ActionResult<Guid?> Protected() => Ok(currentUser.UserId);
}

public sealed record CsrfProbeBody(string Name);

/// <summary>On a disposable database: signed-in callers need real sessions (S1.3c).</summary>
public sealed class CsrfApiFactory : ContainersApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
            services.AddControllers().AddApplicationPart(typeof(CsrfProbeController).Assembly));
    }
}

/// <summary>
/// S1.3b, security-zone §5.2: the CSRF endpoint, the Origin/Referer check (layer 3) and the
/// user-bound anti-forgery token (layer 2) on every state-changing request.
/// </summary>
public sealed class CsrfProtectionTests(CsrfApiFactory factory) : IClassFixture<CsrfApiFactory>
{
    private const string AnonymousPath = "/api/v1/test-csrf/anonymous";
    private const string ProtectedPath = "/api/v1/test-csrf/protected";

    // ---- GET /api/v1/auth/csrf ----

    [Fact]
    public async Task CsrfEndpoint_Anonymous_ReturnsTokenAndSetsAHardenedCookie()
    {
        using var client = RawClient();
        using var response = await client.GetAsync(TestFrontend.CsrfPath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
        var token = (await response.Content.ReadFromJsonAsync<LearningPlatform.Contracts.Identity.CsrfTokenResponse>())!.Token;
        Assert.False(string.IsNullOrWhiteSpace(token));

        var setCookie = Assert.Single(response.Headers.GetValues(HeaderNames.SetCookie), value => value.StartsWith("lp_csrf=", StringComparison.Ordinal));
        var attributes = setCookie.Split(';').Skip(1).Select(part => part.Trim().ToLowerInvariant()).ToList();
        Assert.Contains("httponly", attributes);
        Assert.Contains("secure", attributes);
        Assert.Contains("samesite=strict", attributes);
        Assert.Contains("path=/", attributes);
        Assert.DoesNotContain(attributes, attribute => attribute.StartsWith("domain=", StringComparison.Ordinal));
        Assert.NotEqual(setCookie.Split(';')[0]["lp_csrf=".Length..], token); // the request token is not the cookie token
    }

    [Fact]
    public async Task CsrfEndpoint_CarriesEveryApprovedSecurityHeaderExactlyOnce()
    {
        // S1.8b A4 (T7): Antiforgery's own default "X-Frame-Options: SAMEORIGIN" must not replace the approved DENY.
        using var client = RawClient();
        using var response = await client.GetAsync(TestFrontend.CsrfPath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        foreach (var (name, value) in SecurityHeadersMiddleware.Headers)
        {
            Assert.True(response.Headers.TryGetValues(name, out var values), $"{name} missing");
            Assert.Equal([value], values);
        }
    }

    // ---- Origin / Referer (layer 3) ----

    [Theory]
    [InlineData("https://frontend.test", null, HttpStatusCode.NoContent)]
    [InlineData("HTTPS://FRONTEND.TEST", null, HttpStatusCode.NoContent)]
    [InlineData("https://frontend.test:443", null, HttpStatusCode.NoContent)]
    [InlineData(null, "https://frontend.test/bn/login?next=%2Fstudent", HttpStatusCode.NoContent)]
    [InlineData("https://evil.test", null, HttpStatusCode.Forbidden)]
    [InlineData("http://frontend.test", null, HttpStatusCode.Forbidden)]
    [InlineData("https://frontend.test:8443", null, HttpStatusCode.Forbidden)]
    [InlineData("https://frontend.test.evil.test", null, HttpStatusCode.Forbidden)]
    [InlineData("https://frontend.test/path", null, HttpStatusCode.Forbidden)]
    [InlineData("null", null, HttpStatusCode.Forbidden)]
    [InlineData("https://evil.test", "https://frontend.test/bn/login", HttpStatusCode.Forbidden)]
    [InlineData(null, "https://evil.test/https://frontend.test/", HttpStatusCode.Forbidden)]
    [InlineData(null, "https://user@frontend.test/", HttpStatusCode.Forbidden)]
    [InlineData(null, "/bn/login", HttpStatusCode.Forbidden)]
    [InlineData(null, null, HttpStatusCode.Forbidden)]
    public async Task OriginCheck_AllowsOnlyTheConfiguredFrontend(string? origin, string? referer, HttpStatusCode expected)
    {
        using var client = RawClient();
        var csrf = await TestFrontend.FetchCsrfAsync(client);
        using var request = Unsafe(HttpMethod.Post, AnonymousPath, csrf, origin);
        if (referer is not null)
        {
            request.Headers.TryAddWithoutValidation(HeaderNames.Referer, referer);
        }

        using var response = await client.SendAsync(request);

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.Forbidden)
        {
            await AssertProblemAsync(response, "auth.origin_invalid");
        }
    }

    [Theory]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    [InlineData("POST")]
    public async Task EveryStateChangingMethod_IsChecked(string method)
    {
        using var client = RawClient();
        var csrf = await TestFrontend.FetchCsrfAsync(client);

        using var withoutOrigin = Unsafe(new HttpMethod(method), AnonymousPath, csrf, origin: null);
        using var withoutToken = Unsafe(new HttpMethod(method), AnonymousPath, csrf: null);
        using var valid = Unsafe(new HttpMethod(method), AnonymousPath, csrf);

        await AssertProblemAsync(await client.SendAsync(withoutOrigin), "auth.origin_invalid");
        await AssertProblemAsync(await client.SendAsync(withoutToken), "auth.csrf_invalid");
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(valid)).StatusCode);
    }

    [Fact]
    public async Task SafeMethods_NeedNeitherOriginNorToken()
    {
        using var client = RawClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(AnonymousPath)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/health/live"))).StatusCode);
    }

    [Fact]
    public async Task UnknownRoute_StateChanging_Keeps404()
    {
        using var client = RawClient();

        using var response = await client.PostAsync("/api/v1/does-not-exist", content: null);

        await AssertProblemAsync(response, "resource.not_found", HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task OriginCheck_RunsBeforeAuthentication()
    {
        using var client = RawClient();

        using var response = await client.PostAsync(ProtectedPath, content: null);

        await AssertProblemAsync(response, "auth.origin_invalid");
    }

    [Fact]
    public async Task MinimalApiEndpoints_AreProtectedToo()
    {
        using var client = RawClient();
        using var withoutOrigin = new HttpRequestMessage(HttpMethod.Post, "/health/live");
        using var withoutToken = new HttpRequestMessage(HttpMethod.Post, "/health/live");
        withoutToken.Headers.Add(HeaderNames.Origin, TestFrontend.Origin);

        await AssertProblemAsync(await client.SendAsync(withoutOrigin), "auth.origin_invalid");
        await AssertProblemAsync(await client.SendAsync(withoutToken), "auth.csrf_invalid");
    }

    // ---- Anti-forgery token (layer 2) ----

    [Fact]
    public async Task Token_MissingOrInvalid_IsRejected()
    {
        using var client = RawClient();
        var csrf = await TestFrontend.FetchCsrfAsync(client);
        var other = await TestFrontend.FetchCsrfAsync(client);

        var cases = new (string Description, string? Cookie, string? Header)[]
        {
            ("no cookie, no header", null, null),
            ("header without cookie", null, csrf.RequestToken),
            ("cookie without header", csrf.Cookie, null),
            ("header from another cookie", csrf.Cookie, other.RequestToken),
            ("garbage header", csrf.Cookie, "not-a-token"),
            ("cookie value as header", csrf.Cookie, csrf.Cookie["lp_csrf=".Length..]),
        };

        foreach (var (description, cookie, header) in cases)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, AnonymousPath);
            request.Headers.Add(HeaderNames.Origin, TestFrontend.Origin);
            if (cookie is not null)
            {
                request.Headers.Add(HeaderNames.Cookie, cookie);
            }

            if (header is not null)
            {
                request.Headers.Add(CsrfSetup.HeaderName, header);
            }

            using var response = await client.SendAsync(request);
            Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{description}: {response.StatusCode}");
            await AssertProblemAsync(response, "auth.csrf_invalid");
            Assert.DoesNotContain(csrf.RequestToken, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Token_IsCheckedBeforeTheBodyIsRead()
    {
        using var client = RawClient();
        var csrf = await TestFrontend.FetchCsrfAsync(client);

        using var withoutToken = Unsafe(HttpMethod.Post, "/api/v1/test-csrf/body", csrf: null);
        withoutToken.Content = new StringContent("{ not json", Encoding.UTF8, "application/json");
        using var withToken = Unsafe(HttpMethod.Post, "/api/v1/test-csrf/body", csrf);
        withToken.Content = new StringContent("{ not json", Encoding.UTF8, "application/json");

        await AssertProblemAsync(await client.SendAsync(withoutToken), "auth.csrf_invalid");

        // With a valid token the request reaches model binding. (Pre-existing behavior: this framework
        // validation response is served as application/json, so only status and code are checked here.)
        using var bound = await client.SendAsync(withToken);
        Assert.Equal(HttpStatusCode.BadRequest, bound.StatusCode);
        using var body = JsonDocument.Parse(await bound.Content.ReadAsStringAsync());
        Assert.Equal("validation.failed", body.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task ProtectedEndpoint_AnonymousCaller_Gets401BeforeTheTokenCheck()
    {
        using var client = RawClient();

        using var response = await client.SendAsync(Unsafe(HttpMethod.Post, ProtectedPath, csrf: null));

        await AssertProblemAsync(response, "auth.unauthenticated", HttpStatusCode.Unauthorized);
    }

    /// <summary>Approved decision D-8: the token is bound to the caller it was issued to.</summary>
    [Fact]
    public async Task Token_IsBoundToTheCaller()
    {
        var sessionA = await TestSessions.CreateAsync(factory);
        var accessA = sessionA.AccessToken;
        var accessA2 = (await TestSessions.AddSessionAsync(factory, sessionA.UserId, sessionA.Role)).AccessToken; // same user, other session
        var accessB = (await TestSessions.CreateAsync(factory)).AccessToken;
        using var client = RawClient();

        var anonymousToken = await TestFrontend.FetchCsrfAsync(client);
        var tokenForA = await TestFrontend.FetchCsrfAsync(client, AccessCookie(accessA));

        Assert.Equal(HttpStatusCode.Forbidden, (await SendProtectedAsync(client, anonymousToken, accessA)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendProtectedAsync(client, tokenForA, accessA)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendProtectedAsync(client, tokenForA, accessA2)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendProtectedAsync(client, tokenForA, accessB)).StatusCode);

        // A token issued to a signed-in user does not work once the caller is anonymous (e.g. expired access token).
        using var anonymousRequest = Unsafe(HttpMethod.Post, AnonymousPath, tokenForA);
        await AssertProblemAsync(await client.SendAsync(anonymousRequest), "auth.csrf_invalid");
    }

    [Theory]
    [InlineData("en", "Security check failed", "Request origin not allowed")]
    [InlineData("bn", "নিরাপত্তা যাচাই ব্যর্থ হয়েছে", "অনুরোধের উৎস অনুমোদিত নয়")]
    public async Task Rejections_AreLocalized_AndKeepTheirCodes(string language, string csrfTitle, string originTitle)
    {
        using var client = RawClient();
        using var noToken = Unsafe(HttpMethod.Post, AnonymousPath, csrf: null);
        using var noOrigin = Unsafe(HttpMethod.Post, AnonymousPath, csrf: null, origin: null);
        noToken.Headers.Add("Accept-Language", language);
        noOrigin.Headers.Add("Accept-Language", language);

        var csrfBody = await AssertProblemAsync(await client.SendAsync(noToken), "auth.csrf_invalid");
        var originBody = await AssertProblemAsync(await client.SendAsync(noOrigin), "auth.origin_invalid");

        Assert.Equal(csrfTitle, csrfBody.GetProperty("title").GetString());
        Assert.Equal(originTitle, originBody.GetProperty("title").GetString());
        Assert.False(string.IsNullOrEmpty(csrfBody.GetProperty("correlationId").GetString()));
    }

    [Fact]
    public void Start_InsecureCookiesOutsideDevelopment_Fails()
    {
        using var insecure = new ApiFactory().WithWebHostBuilder(builder => builder.UseSetting("Auth:Cookies:Secure", "false"));

        var exception = Assert.ThrowsAny<Exception>(() => insecure.CreateClient());

        Assert.Contains("Auth:Cookies:Secure must be true outside Development", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task BrowserClient_UsedByOtherTests_PassesBothChecks()
    {
        using var client = factory.CreateBrowserClient();

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync(AnonymousPath, content: null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/test-csrf/body", new CsrfProbeBody("ok"))).StatusCode);
    }

    private HttpClient RawClient() => factory.CreateDefaultClient(TestFrontend.BaseAddress);

    private static HttpRequestMessage Unsafe(HttpMethod method, string path, TestFrontend.CsrfTokens? csrf, string? origin = TestFrontend.Origin)
    {
        var request = new HttpRequestMessage(method, path);
        if (origin is not null)
        {
            request.Headers.TryAddWithoutValidation(HeaderNames.Origin, origin);
        }

        if (csrf is not null)
        {
            request.Headers.Add(HeaderNames.Cookie, csrf.Cookie);
            request.Headers.Add(CsrfSetup.HeaderName, csrf.RequestToken);
        }

        return request;
    }

    private static async Task<HttpResponseMessage> SendProtectedAsync(HttpClient client, TestFrontend.CsrfTokens csrf, string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, ProtectedPath);
        request.Headers.Add(HeaderNames.Origin, TestFrontend.Origin);
        request.Headers.Add(HeaderNames.Cookie, $"{csrf.Cookie}; {AccessCookie(accessToken)}");
        request.Headers.Add(CsrfSetup.HeaderName, csrf.RequestToken);
        return await client.SendAsync(request);
    }

    private static string AccessCookie(string accessToken) => $"{AuthCookieNames.AccessToken}={accessToken}";

    private static async Task<JsonElement> AssertProblemAsync(
        HttpResponseMessage response,
        string code,
        HttpStatusCode status = HttpStatusCode.Forbidden)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, body.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrEmpty(body.RootElement.GetProperty("traceId").GetString()));
        return body.RootElement.Clone();
    }
}
