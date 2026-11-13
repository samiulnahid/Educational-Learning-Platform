using System.Net;
using System.Net.Http.Json;
using System.Text;
using LearningPlatform.API.Common.Extensions;
using LearningPlatform.API.Common.Security;
using LearningPlatform.API.Common.Security.Csrf;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Net.Http.Headers;

namespace LearningPlatform.IntegrationTests.Platform;

/// <summary>The approved API security headers (S2.7 step 1) and the exactly-once assertion shared by the tests.</summary>
public static class SecurityHeaderAssertions
{
    public const string ApiPolicy = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";

    /// <summary>The approved set (owner decisions D5, D7), with the API policy.</summary>
    public static readonly (string Name, string Value)[] Expected =
    [
        ("Content-Security-Policy", ApiPolicy),
        ("X-Frame-Options", "DENY"),
        ("X-Content-Type-Options", "nosniff"),
        ("Referrer-Policy", "strict-origin-when-cross-origin"),
        ("Permissions-Policy", "camera=(), microphone=(), geolocation=(), usb=()"),
        ("Cross-Origin-Resource-Policy", "same-site"),
        ("Cache-Control", "no-store"),
    ];

    /// <summary>
    /// Swagger UI's own cache header on its page (Swashbuckle). The middleware never overrides a Cache-Control that a
    /// component set itself (it is a default), so the Swagger UI page keeps this value; Swagger is never enabled in
    /// Production.
    /// </summary>
    public const string SwaggerUiCacheControl = "max-age=0, private";

    /// <summary>
    /// Each approved header exactly once. Cache-Control is one header value that includes no-store, unless
    /// <paramref name="cacheControl"/> names the exact value a component set itself.
    /// </summary>
    public static void AssertApprovedHeaders(
        HttpResponseMessage response, string label, string csp = ApiPolicy, string? cacheControl = null)
    {
        foreach (var (name, value) in Expected)
        {
            Assert.True(response.Headers.TryGetValues(name, out var values), $"{name} missing on {label}");
            var list = values.ToList();
            Assert.True(list.Count == 1, $"{name} sent {list.Count} times on {label}");
            if (name == "Cache-Control" && cacheControl is not null)
            {
                Assert.Equal(cacheControl, list[0]);
            }
            else if (name == "Cache-Control")
            {
                Assert.True(response.Headers.CacheControl?.NoStore == true, $"no-store missing on {label}: {list[0]}");
            }
            else
            {
                Assert.Equal(name == "Content-Security-Policy" ? csp : value, list[0]);
            }
        }
    }
}

/// <summary>
/// S1.8, completed in S2.7 step 1 (security-zone §5.12): every API response carries the approved security headers
/// exactly once, whichever part of the pipeline produced it, including <c>Cache-Control: no-store</c> on responses
/// produced before a controller action. Authorization refusals and signed-in responses need a database and are in
/// <c>Security/SecurityHeadersWithSessionTests</c>. Swagger and HSTS per environment are below.
/// </summary>
public sealed class SecurityHeadersTests(ValidationApiFactory factory) : IClassFixture<ValidationApiFactory>
{
    [Fact]
    public void TheMiddlewareSendsExactlyTheApprovedSet()
    {
        Assert.Equal(SecurityHeaderAssertions.Expected, SecurityHeadersMiddleware.Headers.Select(h => (h.Key, h.Value)));
    }

    [Theory]
    [InlineData("GET", "/api/v1/system/info", HttpStatusCode.OK)] // a controller success
    [InlineData("GET", "/api/v1/does-not-exist", HttpStatusCode.NotFound)] // status-code pages
    [InlineData("GET", "/api/v1/me", HttpStatusCode.Unauthorized)] // the authentication challenge
    [InlineData("POST", "/api/v1/auth/logout", HttpStatusCode.Forbidden)] // the Origin check (no Origin header)
    [InlineData("GET", "/api/v1/test-validation/result-error", HttpStatusCode.NotFound)] // a controller Result error
    [InlineData("GET", "/api/v1/test-validation/unexpected-failure", HttpStatusCode.InternalServerError)] // exception handler
    [InlineData("GET", "/health/live", HttpStatusCode.OK)] // a non-controller endpoint (health)
    [InlineData("GET", "/health/ready", HttpStatusCode.ServiceUnavailable)] // health with its dependencies down
    public async Task EveryKindOfResponse_CarriesTheHeadersOnce(string method, string path, HttpStatusCode status)
    {
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        Assert.Equal(status, response.StatusCode);
        SecurityHeaderAssertions.AssertApprovedHeaders(response, $"{method} {path}");
    }

    [Fact]
    public async Task A204_CarriesTheHeadersOnce()
    {
        using var client = factory.CreateBrowserClient();

        using var response = await client.PostAsync("/api/v1/test-csrf/anonymous", content: null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        SecurityHeaderAssertions.AssertApprovedHeaders(response, "204");
    }

    [Fact]
    public async Task TheAutomatic400s_CarryTheHeadersOnce()
    {
        using var client = factory.CreateBrowserClient();

        // Model binding (an unreadable body), answered by [ApiController] before the action.
        using var unreadable = await client.PostAsync(
            "/api/v1/test-validation/validated",
            new StringContent("{ not json", Encoding.UTF8, "application/json"));
        // FluentValidation's global action filter, also before the action.
        using var invalid = await client.PostAsJsonAsync("/api/v1/test-validation/validated", new ProbeRequest(null, 99));

        Assert.Equal(HttpStatusCode.BadRequest, unreadable.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        SecurityHeaderAssertions.AssertApprovedHeaders(unreadable, "model-binding 400");
        SecurityHeaderAssertions.AssertApprovedHeaders(invalid, "validation 400");
    }

    [Fact]
    public async Task TheCsrfRefusal_CarriesTheHeadersOnce()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = TestFrontend.BaseAddress });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/test-csrf/anonymous");
        request.Headers.Add(HeaderNames.Origin, TestFrontend.Origin); // the Origin passes; no anti-forgery token

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("auth.csrf_invalid", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        SecurityHeaderAssertions.AssertApprovedHeaders(response, "CSRF 403");
    }

    [Fact]
    public async Task TheCsrfTokenEndpoint_CarriesTheHeadersOnce()
    {
        // Antiforgery sets its own cache headers when it issues a token; there must still be exactly one, with no-store.
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = TestFrontend.BaseAddress });

        using var response = await client.GetAsync(TestFrontend.CsrfPath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        SecurityHeaderAssertions.AssertApprovedHeaders(response, "GET /auth/csrf");
    }

    [Fact]
    public async Task TheRateLimiter429_CarriesTheHeadersOnce()
    {
        using var limited = factory.WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:Csrf:PermitLimit", "1"));
        using var client = limited.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = TestFrontend.BaseAddress });

        using var first = await client.GetAsync(TestFrontend.CsrfPath);
        using var second = await client.GetAsync(TestFrontend.CsrfPath);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
        SecurityHeaderAssertions.AssertApprovedHeaders(second, "429");
    }

    [Fact]
    public async Task AnUnexpectedFailure_RevealsNothingOfTheException()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/v1/test-validation/unexpected-failure");

        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("probe internals", body, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OutsideDevelopment_Swagger_KeepsTheStrictPolicy()
    {
        // The test host is not Development, yet has Swagger enabled: the UI exception must not apply (D6).
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/swagger/index.html");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        SecurityHeaderAssertions.AssertApprovedHeaders(
            response, "swagger outside Development", cacheControl: SecurityHeaderAssertions.SwaggerUiCacheControl);
    }

    // ---- HSTS (D4) ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Hsts_OneYear_WithoutSubdomainsOrPreload_OnHttpsOutsideDevelopment()
    {
        Assert.Equal(TimeSpan.FromDays(365), ServiceCollectionExtensions.HstsMaxAge);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://api.example.test") });

        using var success = await client.GetAsync("/api/v1/system/info");
        using var error = await client.GetAsync("/api/v1/does-not-exist");

        foreach (var response in new[] { success, error })
        {
            Assert.True(response.Headers.TryGetValues("Strict-Transport-Security", out var values));
            Assert.Equal(["max-age=31536000"], values);
        }
    }

    [Fact]
    public async Task Hsts_NotOnPlainHttp()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://api.example.test") });

        using var response = await client.GetAsync("/api/v1/system/info");

        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
    }
}

/// <summary>A Development host (Swagger enabled by appsettings.Development.json), for the Swagger UI exception (D6).</summary>
public sealed class DevelopmentApiFactory : ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseEnvironment("Development");
    }
}

/// <summary>A Production host with the Production configuration for Swagger (disabled).</summary>
public sealed class ProductionApiFactory : ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseEnvironment("Production");
        // ApiFactory enables Swagger for every test host; restore the value of appsettings.Production.json.
        builder.UseSetting("Swagger:Enabled", ProductionSwaggerSetting());
    }

    /// <summary>Swagger:Enabled as the API's own appsettings.json + appsettings.Production.json define it.</summary>
    public static string? ProductionSwaggerSetting() =>
        new ConfigurationBuilder()
            .SetBasePath(ApiContentRoot())
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile("appsettings.Production.json", optional: false)
            .Build()["Swagger:Enabled"];

    private static string ApiContentRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "src", "LearningPlatform.API");
            if (File.Exists(Path.Combine(candidate, "appsettings.Production.json")))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("The API project (src/LearningPlatform.API) was not found.");
    }
}

public sealed class SwaggerDevelopmentTests(DevelopmentApiFactory factory) : IClassFixture<DevelopmentApiFactory>
{
    [Fact]
    public async Task SwaggerUi_Works_WithItsOwnPolicy_AndTheApiKeepsTheStrictOne()
    {
        using var client = factory.CreateClient();

        using var page = await client.GetAsync("/swagger/index.html");
        var html = await page.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal("text/html", page.Content.Headers.ContentType?.MediaType);
        SecurityHeaderAssertions.AssertApprovedHeaders(
            page, "swagger UI", SecurityHeadersMiddleware.SwaggerUiContentSecurityPolicy, SecurityHeaderAssertions.SwaggerUiCacheControl);
        Assert.Equal(
            "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; "
            + "connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'",
            SecurityHeadersMiddleware.SwaggerUiContentSecurityPolicy);

        // The policy allows no inline script: the page may only use same-origin script files.
        var scripts = System.Text.RegularExpressions.Regex.Matches(html, "<script([^>]*)>(.*?)</script>",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        Assert.NotEmpty(scripts);
        foreach (System.Text.RegularExpressions.Match script in scripts)
        {
            Assert.Contains("src=", script.Groups[1].Value, StringComparison.Ordinal);
            Assert.True(string.IsNullOrWhiteSpace(script.Groups[2].Value), "inline script in Swagger UI");
            Assert.DoesNotContain("http", script.Groups[1].Value, StringComparison.OrdinalIgnoreCase);
        }

        // Every script and stylesheet it references, and the OpenAPI document, load from the same origin.
        var assets = System.Text.RegularExpressions.Regex.Matches(html, "(?:src|href)=\"([^\"]+)\"")
            .Select(match => match.Groups[1].Value)
            .Where(path => path.EndsWith(".js", StringComparison.Ordinal) || path.EndsWith(".css", StringComparison.Ordinal))
            .ToList();
        Assert.NotEmpty(assets);
        foreach (var asset in assets.Append("v1/swagger.json"))
        {
            using var response = await client.GetAsync(new Uri(new Uri("http://localhost/swagger/"), asset.TrimStart('.', '/')));
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{asset}: {response.StatusCode}");
            // CORP same-site never blocks the UI's own same-origin assets; sent exactly once on each.
            Assert.Equal(["same-site"], response.Headers.GetValues("Cross-Origin-Resource-Policy"));
        }

        // The API itself keeps the strict policy in Development.
        using var api = await client.GetAsync("/api/v1/system/info");
        SecurityHeaderAssertions.AssertApprovedHeaders(api, "API in Development");
    }

    [Fact]
    public async Task NoHstsInDevelopment()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://api.example.test") });

        using var response = await client.GetAsync("/api/v1/system/info");

        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
    }
}

public sealed class SwaggerProductionTests(ProductionApiFactory factory) : IClassFixture<ProductionApiFactory>
{
    [Fact]
    public async Task Swagger_IsDisabled_AndEveryPathHasTheStrictPolicy()
    {
        Assert.Equal("False", ProductionApiFactory.ProductionSwaggerSetting(), ignoreCase: true);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://api.example.test") });

        foreach (var path in new[] { "/swagger/index.html", "/swagger/v1/swagger.json" })
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            SecurityHeaderAssertions.AssertApprovedHeaders(response, $"Production {path}");
            Assert.Equal(["max-age=31536000"], response.Headers.GetValues("Strict-Transport-Security"));
        }
    }
}
