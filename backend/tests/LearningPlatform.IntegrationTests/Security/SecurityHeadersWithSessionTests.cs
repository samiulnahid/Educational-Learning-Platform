using System.Net;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using LearningPlatform.IntegrationTests.Platform;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Own container: signed-in requests need a real database (sessions are checked on every request).</summary>
public sealed class SecurityHeadersSessionApiFactory : AuthApiFactory;

/// <summary>
/// S2.7 step 1: the approved security headers, exactly once, with <c>Cache-Control: no-store</c>, on the responses that
/// need a signed-in caller or the database: the authorization refusal (decided before the action), signed-in
/// successes (200, 204) and the localization settings (D7: no-store on every API response, localization included).
/// </summary>
public sealed class SecurityHeadersWithSessionTests(SecurityHeadersSessionApiFactory factory)
    : IClassFixture<SecurityHeadersSessionApiFactory>
{
    [Theory]
    [InlineData("/api/v1/roles")] // roles.manage (authorization policy)
    [InlineData("/api/v1/audit-logs")] // audit.read (authorization policy)
    public async Task TheAuthorizationRefusal_CarriesTheHeadersOnce(string path)
    {
        var student = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", student.Cookie);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("auth.forbidden", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        SecurityHeaderAssertions.AssertApprovedHeaders(response, $"403 {path}");
    }

    [Fact]
    public async Task SignedInSuccesses_CarryTheHeadersOnce()
    {
        var student = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        using var client = factory.CreateBrowserClient();

        using var me = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        me.Headers.Add("Cookie", student.Cookie);
        using var meResponse = await client.SendAsync(me);

        // A state-changing 204 with the session-bound anti-forgery token (the browser client fetches it with the
        // cookie): ending another session of the same user.
        var other = await TestSessions.AddSessionAsync(factory, student.UserId, SystemRoles.Student);
        using var end = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/me/sessions/{other.SessionId}");
        end.Headers.Add("Cookie", student.Cookie);
        using var endResponse = await client.SendAsync(end);

        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, endResponse.StatusCode);
        SecurityHeaderAssertions.AssertApprovedHeaders(meResponse, "GET /me");
        SecurityHeaderAssertions.AssertApprovedHeaders(endResponse, "DELETE /me/sessions/{id}");
    }

    [Fact]
    public async Task TheLocalizationSettings_AreNoStore()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/v1/localization");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        SecurityHeaderAssertions.AssertApprovedHeaders(response, "GET /localization");
    }

    [Fact]
    public async Task TheReadinessCheck_IsNoStore_WithItsDependenciesUp()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/ready");

        SecurityHeaderAssertions.AssertApprovedHeaders(response, $"GET /health/ready ({(int)response.StatusCode})");
    }
}
