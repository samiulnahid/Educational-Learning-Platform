using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Own container for the logout tests.</summary>
public sealed class LogoutApiFactory : AuthApiFactory;

/// <summary>
/// S1.3e: <c>POST /api/v1/auth/logout</c>. Revokes only the caller's own session (from a valid access token
/// and/or the refresh cookie), works after the access token expired, is idempotent, always answers 204 and
/// clears both cookies, and audits each session it actually revokes.
/// </summary>
public sealed class LogoutTests(LogoutApiFactory factory) : IClassFixture<LogoutApiFactory>, IDisposable
{
    private const string MePath = "/api/v1/test-auth/me";
    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    public void Dispose() => factory.Clock.Reset();

    [Fact]
    public async Task Logout_WithAccessAndRefreshCookies_RevokesTheSession_ClearsCookies_AndAudits()
    {
        var session = await SignInAsync();

        var response = await LogoutAsync($"{session.AccessCookie}; {session.RefreshCookie}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        RefreshTests.AssertCookiesCleared(response);
        AssertRevokedForLogout(session);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(MePath, session.AccessCookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(session.RefreshCookie)).StatusCode);
    }

    [Fact]
    public async Task Logout_AfterTheAccessTokenExpired_UsesTheRefreshCookie()
    {
        var session = await SignInAsync();
        factory.Clock.Advance(TimeSpan.FromMinutes(20));

        var response = await LogoutAsync($"{session.AccessCookie}; {session.RefreshCookie}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        AssertRevokedForLogout(session);
    }

    [Fact]
    public async Task Logout_WithOnlyAValidAccessToken_RevokesItsSession()
    {
        var session = await SignInAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await LogoutAsync(session.AccessCookie)).StatusCode);

        AssertRevokedForLogout(session);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("lp_rt=not-a-token")]
    [InlineData("lp_at=not.a.jwt; lp_rt=AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task Logout_WithoutAUsableSession_Still204_AndClearsCookies(string? cookies)
    {
        var auditBefore = _db.Single("SELECT count(*) FROM audit.audit_logs WHERE action = 'auth.sign_out'");

        var response = await LogoutAsync(cookies);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        RefreshTests.AssertCookiesCleared(response);
        Assert.Equal(auditBefore, _db.Single("SELECT count(*) FROM audit.audit_logs WHERE action = 'auth.sign_out'"));
    }

    [Fact]
    public async Task Logout_IsIdempotent_AndAuditsOnlyTheActualRevocation()
    {
        var session = await SignInAsync();
        var cookies = $"{session.AccessCookie}; {session.RefreshCookie}";

        Assert.Equal(HttpStatusCode.NoContent, (await LogoutAsync(cookies)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await LogoutAsync(cookies)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await LogoutAsync(session.RefreshCookie)).StatusCode);

        Assert.Single(_db.Column($"SELECT 1 FROM audit.audit_logs WHERE action = 'auth.sign_out' AND metadata->>'sessionId' = '{session.SessionId}'"));
    }

    [Fact]
    public async Task Logout_OfAnExpiredOrAlreadyRevokedSession_ChangesNothing()
    {
        var expired = await SignInAsync();
        var revoked = await SignInAsync();
        _db.Execute($"UPDATE identity.sessions SET expires_at = now() - interval '1 minute' WHERE id = '{expired.SessionId}'");
        await TestSessions.RevokeAsync(factory, revoked.SessionId, "earlier_reason");

        Assert.Equal(HttpStatusCode.NoContent, (await LogoutAsync(expired.RefreshCookie)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await LogoutAsync(revoked.RefreshCookie)).StatusCode);

        Assert.Equal("earlier_reason", _db.Single($"SELECT revoked_reason FROM identity.sessions WHERE id = '{revoked.SessionId}'"));
        Assert.Equal("<null>", _db.Single($"SELECT coalesce(revoked_reason, '<null>') FROM identity.sessions WHERE id = '{expired.SessionId}'"));
        Assert.Empty(_db.Column($"SELECT 1 FROM audit.audit_logs WHERE action = 'auth.sign_out' AND metadata->>'sessionId' IN ('{revoked.SessionId}', '{expired.SessionId}')"));
    }

    /// <summary>A signed-in user cannot revoke someone else's session, even when presenting its refresh cookie.</summary>
    [Fact]
    public async Task Logout_NeverRevokesAnotherUsersSession()
    {
        var caller = await SignInAsync();
        var otherSessionOfCaller = await SignInAsync(caller.Email);
        var victim = await SignInAsync();

        var response = await LogoutAsync($"{caller.AccessCookie}; {victim.RefreshCookie}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        AssertRevokedForLogout(caller);
        Assert.Equal("<null>", _db.Single($"SELECT coalesce(revoked_at::text, '<null>') FROM identity.sessions WHERE id = '{victim.SessionId}'"));
        Assert.Equal("<null>", _db.Single($"SELECT coalesce(revoked_at::text, '<null>') FROM identity.sessions WHERE id = '{otherSessionOfCaller.SessionId}'"));
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(MePath, victim.AccessCookie)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(MePath, otherSessionOfCaller.AccessCookie)).StatusCode);
    }

    [Fact]
    public async Task Logout_RequiresOriginAndCsrfToken()
    {
        var session = await SignInAsync();
        using var raw = factory.CreateDefaultClient(TestFrontend.BaseAddress);
        using var noToken = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout");
        noToken.Headers.Add("Origin", TestFrontend.Origin);
        noToken.Headers.Add("Cookie", $"{session.AccessCookie}; {session.RefreshCookie}");
        using var foreign = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout");
        foreign.Headers.Add("Origin", "https://evil.test");
        foreign.Headers.Add("Cookie", $"{session.AccessCookie}; {session.RefreshCookie}");

        Assert.Equal("auth.csrf_invalid", await CodeAsync(await raw.SendAsync(noToken)));
        Assert.Equal("auth.origin_invalid", await CodeAsync(await raw.SendAsync(foreign)));
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(MePath, session.AccessCookie)).StatusCode);
    }

    [Fact]
    public async Task SignIn_WithAMalformedRefreshCookie_StillWorks()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.Student);
        using var client = factory.CreateBrowserClient();

        var response = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password, "lp_rt=not-a-token");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private void AssertRevokedForLogout(RefreshTests.SignedInSession session)
    {
        Assert.Equal("logout", _db.Single($"SELECT revoked_reason FROM identity.sessions WHERE id = '{session.SessionId}'"));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.refresh_tokens WHERE session_id = '{session.SessionId}' AND consumed_at IS NULL"));
        var audit = _db.Rows($"SELECT outcome, actor_user_id::text, entity_id FROM audit.audit_logs WHERE action = 'auth.sign_out' AND metadata->>'sessionId' = '{session.SessionId}'").Single();
        Assert.Equal(("Success", session.UserId.ToString(), session.UserId.ToString()), (audit[0], audit[1], audit[2]));
    }

    private async Task<SignedIn> SignInAsync(string? existingEmail = null)
    {
        var email = existingEmail ?? (await TestAccounts.CreateAsync(factory, SystemRoles.Student)).Email;
        using var client = factory.CreateBrowserClient();
        var response = await TestAccounts.LoginAsync(client, email, TestAccounts.Password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = (await response.Content.ReadFromJsonAsync<MeResponse>())!;
        return new SignedIn(
            me.Id,
            me.Session.Id,
            TestAccounts.CookiePair(response, AuthCookieNames.AccessToken)!,
            TestAccounts.CookiePair(response, AuthCookieNames.RefreshToken)!,
            email);
    }

    private async Task<HttpResponseMessage> LogoutAsync(string? cookies)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/logout");
        if (cookies is not null)
        {
            request.Headers.Add("Cookie", cookies);
        }

        return await client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> RefreshAsync(string cookie)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        request.Headers.Add("Cookie", cookie);
        return await client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> GetAsync(string path, string cookie)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", cookie);
        return await client.SendAsync(request);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("code").GetString();
    }

    private sealed record SignedIn(Guid UserId, Guid SessionId, string AccessCookie, string RefreshCookie, string Email)
    {
        public static implicit operator RefreshTests.SignedInSession(SignedIn s) => new(s.UserId, s.SessionId, s.AccessCookie, s.RefreshCookie);
    }
}

/// <summary>The approved refresh (30/minute) and sign-out (20/minute) limits, per IP.</summary>
public sealed class RefreshLogoutRateLimitApiFactory : AuthApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        ApiFactory.UseRealRateLimits(builder);
    }
}

public sealed class RefreshLogoutRateLimitTests(RefreshLogoutRateLimitApiFactory factory) : IClassFixture<RefreshLogoutRateLimitApiFactory>
{
    [Fact]
    public async Task Refresh_AllowsThirtyPerMinute_AndLogout_TwentyPerMinute()
    {
        using var client = factory.CreateBrowserClient();

        for (var i = 0; i < 30; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/v1/auth/refresh", content: null)).StatusCode);
        }

        await LoginRateLimitTests.AssertRateLimitedAsync(await client.PostAsync("/api/v1/auth/refresh", content: null));

        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout", content: null)).StatusCode);
        }

        await LoginRateLimitTests.AssertRateLimitedAsync(await client.PostAsync("/api/v1/auth/logout", content: null));
    }

}

/// <summary>Own host: the browser-like client fetches a CSRF token per request, which shares the CSRF limit.</summary>
public sealed class LanguageRateLimitTests(RefreshLogoutRateLimitApiFactory factory) : IClassFixture<RefreshLogoutRateLimitApiFactory>
{
    /// <summary>The limiter runs before authentication, so even anonymous updates count (20 per IP per minute).</summary>
    [Fact]
    public async Task LanguageUpdate_AllowsTwentyPerMinute()
    {
        using var client = factory.CreateBrowserClient();

        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync("/api/v1/me/language", new UpdateLanguageRequest("en"))).StatusCode);
        }

        await LoginRateLimitTests.AssertRateLimitedAsync(await client.PutAsJsonAsync("/api/v1/me/language", new UpdateLanguageRequest("en")));
    }
}
