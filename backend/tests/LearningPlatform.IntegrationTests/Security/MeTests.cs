using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Platform.Localization;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Own container for the current-user tests.</summary>
public sealed class MeApiFactory : AuthApiFactory;

/// <summary>
/// S1.3f: <c>GET /api/v1/me</c> and <c>PUT /api/v1/me/language</c> against a disposable database.
/// </summary>
public sealed class MeTests(MeApiFactory factory) : IClassFixture<MeApiFactory>
{
    private const string MePath = "/api/v1/me";
    private const string LanguagePath = "/api/v1/me/language";
    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    // ---- GET /me ----

    [Fact]
    public async Task Me_Anonymous_Is401()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync(MePath);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("auth.unauthenticated", await CodeAsync(response));
    }

    [Fact]
    public async Task Me_ReturnsOnlyTheSafeFields_ForTheSessionsOwnUser_WithOneQuery_PlusOneForAStudentsClasses()
    {
        var signedIn = await SignInAsync(SystemRoles.Student);
        factory.Commands.Reset();

        var response = await GetAsync(MePath, signedIn.Cookies);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
        // The session check's query, plus one statement for a Student's class fields (S4.3, owner decision D-C).
        Assert.Equal(2, factory.Commands.Commands.Count);
        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal(
            ["effectiveLanguage", "email", "fullName", "id", "permissions", "preferredLanguage", "role", "session", "studentClassAccess"],
            root.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(["accessTokenExpiresAt", "id"], root.GetProperty("session").EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(["approvedClassIds", "declaredClassId", "primaryClassId"], root.GetProperty("studentClassAccess").EnumerateObject().Select(p => p.Name).Order());

        var me = JsonSerializer.Deserialize<MeResponse>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal(
            (signedIn.Me.Id, signedIn.Me.Email, "Login Test", SystemRoles.Student, (string?)null, "bn"),
            (me.Id, me.Email, me.FullName, me.Role, me.PreferredLanguage, me.EffectiveLanguage));
        Assert.Empty(me.Permissions);
        Assert.Equal(signedIn.Me.Session, me.Session); // same session and the same access-token expiry
        foreach (var forbidden in new[] { "password", "stamp", "hash", "lockout", "access_failed", "concurrency", signedIn.AccessValue })
        {
            Assert.DoesNotContain(forbidden, json, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData(SystemRoles.SuperAdmin, true)]
    [InlineData(SystemRoles.AcademicAdmin, false)]
    [InlineData(SystemRoles.Marketing, false)]
    [InlineData(SystemRoles.Student, false)]
    public async Task Me_PermissionsFollowTheCurrentRules(string role, bool all)
    {
        var signedIn = await SignInAsync(role);

        var me = await (await GetAsync(MePath, signedIn.Cookies)).Content.ReadFromJsonAsync<MeResponse>();

        Assert.Equal(role, me!.Role);
        Assert.Equal(all ? Permissions.All : [], me.Permissions);
    }

    [Theory]
    [InlineData(SystemRoles.SuperAdmin)] // signed in through the second sign-in step
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    public async Task SignInAndMe_ForEveryRoleButStudent_HaveNoStudentClasses_AndMeStillNeedsOneQuery(string role)
    {
        // S4.3 (owner decision D-C): the Student fields are null for every other role, without a further query.
        var signedIn = await SignInAsync(role);
        Assert.Null(signedIn.Me.StudentClassAccess);
        factory.Commands.Reset();

        var response = await GetAsync(MePath, signedIn.Cookies);

        Assert.Single(factory.Commands.Commands);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("studentClassAccess").ValueKind);
    }

    [Theory]
    [InlineData("revoked")]
    [InlineData("expired")]
    [InlineData("stamp")]
    [InlineData("garbage")]
    public async Task Me_UnusableSession_Is401(string kind)
    {
        var signedIn = await SignInAsync(SystemRoles.Student);
        var cookies = signedIn.Cookies;
        switch (kind)
        {
            case "revoked":
                await TestSessions.RevokeAsync(factory, signedIn.Me.Session.Id);
                break;
            case "expired":
                _db.Execute($"UPDATE identity.sessions SET expires_at = now() - interval '1 second' WHERE id = '{signedIn.Me.Session.Id}'");
                break;
            case "stamp":
                _db.Execute($"UPDATE identity.users SET security_stamp = 'changed-{Guid.NewGuid():N}' WHERE id = '{signedIn.Me.Id}'");
                break;
            default:
                cookies = $"{AuthCookieNames.AccessToken}=not.a.token";
                break;
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(MePath, cookies)).StatusCode);
    }

    // ---- PUT /me/language ----

    [Fact]
    public async Task Language_SetEnBnAndNull_IsPersisted_AndKeepsTheSessionValid()
    {
        var signedIn = await SignInAsync(SystemRoles.Student);

        Assert.Equal(new LanguagePreferenceResponse("en", "en"), await PutLanguageAsync(signedIn.Cookies, "en"));
        Assert.Equal("en", _db.Single($"SELECT preferred_language_code FROM identity.users WHERE id = '{signedIn.Me.Id}'"));
        var me = await (await GetAsync(MePath, signedIn.Cookies)).Content.ReadFromJsonAsync<MeResponse>();
        Assert.Equal(("en", "en"), (me!.PreferredLanguage, me.EffectiveLanguage)); // same session still valid

        Assert.Equal(new LanguagePreferenceResponse("bn", "bn"), await PutLanguageAsync(signedIn.Cookies, "bn"));
        Assert.Equal("bn", _db.Single($"SELECT preferred_language_code FROM identity.users WHERE id = '{signedIn.Me.Id}'"));

        Assert.Equal(new LanguagePreferenceResponse(null, "bn"), await PutLanguageAsync(signedIn.Cookies, null)); // platform default
        Assert.Equal("<null>", _db.Single($"SELECT coalesce(preferred_language_code, '<null>') FROM identity.users WHERE id = '{signedIn.Me.Id}'"));
        Assert.Equal("t", _db.Single($"SELECT (updated_at IS NOT NULL)::text::char FROM identity.users WHERE id = '{signedIn.Me.Id}'"));
    }

    [Theory]
    [InlineData("\"fr\"")]
    [InlineData("\"BN\"")]
    [InlineData("\"\"")]
    [InlineData("\"en-US\"")]
    public async Task Language_UnsupportedValues_Are400_AndChangeNothing(string jsonValue)
    {
        var signedIn = await SignInAsync(SystemRoles.Student);

        var response = await SendLanguageAsync(signedIn.Cookies, $"{{\"language\":{jsonValue}}}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await CodeAsync(response));
        Assert.Equal("<null>", _db.Single($"SELECT coalesce(preferred_language_code, '<null>') FROM identity.users WHERE id = '{signedIn.Me.Id}'"));
    }

    [Fact]
    public async Task Language_DisabledLanguage_Is400()
    {
        var signedIn = await SignInAsync(SystemRoles.Student);
        var store = factory.Services.GetRequiredService<LocalizationSettingsStore>();
        _db.Execute("UPDATE platform.languages SET is_enabled = false WHERE code = 'en'");
        try
        {
            await store.RefreshAsync();

            var response = await SendLanguageAsync(signedIn.Cookies, "{\"language\":\"en\"}");

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("<null>", _db.Single($"SELECT coalesce(preferred_language_code, '<null>') FROM identity.users WHERE id = '{signedIn.Me.Id}'"));
        }
        finally
        {
            _db.Execute("UPDATE platform.languages SET is_enabled = true WHERE code = 'en'");
            await store.RefreshAsync();
        }
    }

    [Fact]
    public async Task Language_ChangesOnlyTheSessionsOwnUser()
    {
        var userA = await SignInAsync(SystemRoles.Student);
        var userB = await SignInAsync(SystemRoles.Student);

        var response = await SendLanguageAsync(userA.Cookies, $"{{\"language\":\"en\",\"userId\":\"{userB.Me.Id}\",\"id\":\"{userB.Me.Id}\"}}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("en", _db.Single($"SELECT preferred_language_code FROM identity.users WHERE id = '{userA.Me.Id}'"));
        Assert.Equal("<null>", _db.Single($"SELECT coalesce(preferred_language_code, '<null>') FROM identity.users WHERE id = '{userB.Me.Id}'"));
    }

    [Fact]
    public async Task Language_RequiresASession_AnOriginAndACsrfToken()
    {
        var signedIn = await SignInAsync(SystemRoles.Student);
        using var raw = factory.CreateDefaultClient(TestFrontend.BaseAddress);

        using var noToken = new HttpRequestMessage(HttpMethod.Put, LanguagePath) { Content = JsonContent.Create(new UpdateLanguageRequest("en")) };
        noToken.Headers.Add("Origin", TestFrontend.Origin);
        noToken.Headers.Add("Cookie", signedIn.Cookies);
        using var foreign = new HttpRequestMessage(HttpMethod.Put, LanguagePath) { Content = JsonContent.Create(new UpdateLanguageRequest("en")) };
        foreign.Headers.Add("Origin", "https://evil.test");
        foreign.Headers.Add("Cookie", signedIn.Cookies);

        Assert.Equal("auth.csrf_invalid", await CodeAsync(await raw.SendAsync(noToken)));
        Assert.Equal("auth.origin_invalid", await CodeAsync(await raw.SendAsync(foreign)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendLanguageAsync(cookies: null, "{\"language\":\"en\"}")).StatusCode);
        Assert.Equal("<null>", _db.Single($"SELECT coalesce(preferred_language_code, '<null>') FROM identity.users WHERE id = '{signedIn.Me.Id}'"));
    }

    [Fact]
    public async Task PublicLocalizationEndpoint_IsUnchanged()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/localization");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("bn", body.RootElement.GetProperty("defaultLanguage").GetString());
    }

    private async Task<SignedIn> SignInAsync(string role)
    {
        var account = await TestAccounts.CreateAsync(factory, role);
        using var client = factory.CreateBrowserClient();

        // S2.5: a SuperAdmin completes the sign-in with a second factor.
        var response = role == SystemRoles.SuperAdmin
            ? await TestTwoFactor.SignInAsync(client, factory, account.Email, (await TestTwoFactor.EnrollAsync(factory, account.Id)).Secret)
            : await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var access = TestAccounts.CookiePair(response, AuthCookieNames.AccessToken)!;
        return new SignedIn(
            (await response.Content.ReadFromJsonAsync<MeResponse>())!,
            $"{access}; {TestAccounts.CookiePair(response, AuthCookieNames.RefreshToken)}",
            access.Split('=', 2)[1]);
    }

    private async Task<LanguagePreferenceResponse?> PutLanguageAsync(string cookies, string? language)
    {
        var response = await SendLanguageAsync(cookies, JsonSerializer.Serialize(new UpdateLanguageRequest(language), new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<LanguagePreferenceResponse>();
    }

    private async Task<HttpResponseMessage> SendLanguageAsync(string? cookies, string json)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Put, LanguagePath)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
        };
        if (cookies is not null)
        {
            request.Headers.Add("Cookie", cookies);
        }

        return await client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> GetAsync(string path, string cookies)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", cookies);
        return await client.SendAsync(request);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("code").GetString();
    }

    private sealed record SignedIn(MeResponse Me, string Cookies, string AccessValue);
}
