using System.Net;
using System.Text.Json;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Own container for the permission tests.</summary>
public sealed class PermissionApiFactory : AuthApiFactory;

/// <summary>
/// S1.3f: <c>[RequirePermission]</c> with the code-defined catalog (D-2). SuperAdmin holds every
/// permission; other roles hold none until S2. Failures are the standard localized <c>403 auth.forbidden</c>.
/// </summary>
public sealed class PermissionAuthorizationTests(PermissionApiFactory factory) : IClassFixture<PermissionApiFactory>
{
    [Theory]
    [InlineData(SystemRoles.SuperAdmin, HttpStatusCode.NoContent)]
    [InlineData(SystemRoles.AcademicAdmin, HttpStatusCode.Forbidden)]
    [InlineData(SystemRoles.Marketing, HttpStatusCode.Forbidden)]
    [InlineData(SystemRoles.Student, HttpStatusCode.Forbidden)]
    public async Task Permission_IsGrantedOnlyByTheCatalogRules(string role, HttpStatusCode expected)
    {
        var session = await TestSessions.CreateAsync(factory, role);

        foreach (var path in new[] { "/api/v1/test-auth/permission/users-read", "/api/v1/test-auth/permission/audit-and-settings" })
        {
            var response = await GetAsync(path, session.Cookie);

            Assert.Equal(expected, response.StatusCode);
            if (expected == HttpStatusCode.Forbidden)
            {
                Assert.Equal("auth.forbidden", (await BodyAsync(response)).GetProperty("code").GetString());
            }
        }
    }

    [Fact]
    public async Task Permission_WithoutASession_Is401()
    {
        var response = await GetAsync("/api/v1/test-auth/permission/users-read", cookie: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("auth.unauthenticated", (await BodyAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Permission_RevokedSession_Is401_EvenForSuperAdmin()
    {
        var session = await TestSessions.CreateAsync(factory, SystemRoles.SuperAdmin);
        await TestSessions.RevokeAsync(factory, session.SessionId);

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync("/api/v1/test-auth/permission/users-read", session.Cookie)).StatusCode);
    }

    /// <summary>A role claim cannot be forged: the session check compares it with the database.</summary>
    [Fact]
    public async Task Permission_TokenClaimingSuperAdmin_ForAStudent_Is401()
    {
        var student = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        var forged = TestSessions.Token(factory, student.UserId, student.SessionId, SystemRoles.SuperAdmin);

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync("/api/v1/test-auth/permission/users-read", $"{AuthCookieNames.AccessToken}={forged}")).StatusCode);
    }

    [Theory]
    [InlineData("en", "Forbidden")]
    [InlineData("bn", null)]
    public async Task Forbidden_IsLocalized_AndKeepsItsCode(string language, string? englishTitle)
    {
        var session = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/test-auth/permission/users-read");
        request.Headers.Add("Cookie", session.Cookie);
        request.Headers.Add("Accept-Language", language);

        var body = await BodyAsync(await client.SendAsync(request));

        Assert.Equal("auth.forbidden", body.GetProperty("code").GetString());
        var title = body.GetProperty("title").GetString()!;
        if (englishTitle is null)
        {
            Assert.Matches(@"\p{IsBengali}", title);
        }
        else
        {
            Assert.Equal(englishTitle, title);
        }
    }

    [Fact]
    public void UnknownPermission_IsRejectedWhenDeclared()
    {
        Assert.Throws<ArgumentException>(() => new RequirePermissionAttribute("users.delete-everything"));
        Assert.Equal("permission:" + Permissions.UsersRead, new RequirePermissionAttribute(Permissions.UsersRead).Policy);
    }

    private async Task<HttpResponseMessage> GetAsync(string path, string? cookie)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        return await client.SendAsync(request);
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }
}
