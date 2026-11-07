using System.Net;
using LearningPlatform.API.Common.Security;

namespace LearningPlatform.IntegrationTests.Platform;

/// <summary>
/// S1.8: every API response carries the minimal security headers exactly once (the frontend sends the same set),
/// whichever part of the pipeline produced it.
/// </summary>
public sealed class SecurityHeadersTests(ValidationApiFactory factory) : IClassFixture<ValidationApiFactory>
{
    private static readonly (string Name, string Value)[] Expected =
    [
        ("Content-Security-Policy", "frame-ancestors 'none'"),
        ("X-Frame-Options", "DENY"),
        ("X-Content-Type-Options", "nosniff"),
        ("Referrer-Policy", "strict-origin-when-cross-origin"),
    ];

    [Fact]
    public void TheMiddlewareSendsExactlyTheApprovedSet()
    {
        Assert.Equal(Expected, SecurityHeadersMiddleware.Headers.Select(h => (h.Key, h.Value)));
    }

    [Theory]
    [InlineData("GET", "/api/v1/system/info", HttpStatusCode.OK)] // a controller success
    [InlineData("GET", "/api/v1/does-not-exist", HttpStatusCode.NotFound)] // status-code pages
    [InlineData("GET", "/api/v1/me", HttpStatusCode.Unauthorized)] // the authentication challenge
    [InlineData("POST", "/api/v1/auth/logout", HttpStatusCode.Forbidden)] // the Origin check (no Origin header)
    [InlineData("GET", "/api/v1/test-validation/result-error", HttpStatusCode.NotFound)] // a controller Result error
    [InlineData("GET", "/api/v1/test-validation/unexpected-failure", HttpStatusCode.InternalServerError)] // exception handler
    [InlineData("GET", "/health/live", HttpStatusCode.OK)] // a non-controller endpoint
    public async Task EveryKindOfResponse_CarriesTheHeadersOnce(string method, string path, HttpStatusCode status)
    {
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        Assert.Equal(status, response.StatusCode);
        foreach (var (name, value) in Expected)
        {
            Assert.True(response.Headers.TryGetValues(name, out var values), $"{name} missing on {path}");
            Assert.Equal([value], values);
        }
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
}
