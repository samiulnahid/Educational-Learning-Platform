using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Own container for the session self-service tests.</summary>
public sealed class MySessionsApiFactory : AuthApiFactory;

/// <summary>
/// S1.6a: <c>GET /api/v1/me/sessions</c>, <c>DELETE /api/v1/me/sessions/{id}</c> and
/// <c>POST /api/v1/me/sessions/revoke-others</c> against a disposable database: only the caller's active sessions,
/// order and <c>isCurrent</c>, safe fields only, ownership (another user's session is 404), immediate effect on
/// access and refresh tokens, sign-out when ending the current session, audit, CSRF/Origin, and races with refresh
/// and sign-in.
/// </summary>
public sealed class MySessionsTests(MySessionsApiFactory factory) : IClassFixture<MySessionsApiFactory>, IDisposable
{
    private static readonly string[] SessionFields = ["id", "createdAt", "lastSeenAt", "expiresAt", "ipAddress", "userAgent", "isCurrent"];
    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    public void Dispose() => factory.Clock.Reset();

    // ---- List -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task List_ShowsOnlyTheCallersActiveSessions_MostRecentlySeenFirst_WithTheCurrentOneMarked()
    {
        var start = TestTimeProvider.WholeSecondNow();
        var account = await TestAccounts.CreateAsync(factory);
        var other = await TestAccounts.CreateAsync(factory);
        factory.Clock.FreezeAt(start);
        var oldest = await SignInAsync(account.Email);
        factory.Clock.FreezeAt(start.AddMinutes(1));
        var revoked = await SignInAsync(account.Email);
        factory.Clock.FreezeAt(start.AddMinutes(2));
        var middle = await SignInAsync(account.Email);
        factory.Clock.FreezeAt(start.AddMinutes(3));
        var current = await SignInAsync(account.Email);
        await SignInAsync(other.Email);
        _db.Execute($"UPDATE identity.sessions SET revoked_at = now(), revoked_reason = 'test' WHERE id = '{revoked.SessionId}'");
        _db.Execute($"UPDATE identity.sessions SET expires_at = '{start.AddMinutes(4):O}' WHERE id = '{middle.SessionId}'");

        // The in-memory test server has no client address; give "oldest" a known one and a user agent.
        _db.Execute($"UPDATE identity.sessions SET ip_address = '2001:db8::1234', user_agent = 'Mozilla/5.0 <script>x</script>' WHERE id = '{oldest.SessionId}'");

        // A refresh moves "oldest" to the top (lastSeenAt is the last sign-in or refresh).
        factory.Clock.FreezeAt(start.AddMinutes(4).AddSeconds(-1));
        using (var refreshed = await RefreshAsync(oldest.Refresh))
        {
            Assert.Equal(HttpStatusCode.NoContent, refreshed.StatusCode);
            oldest = oldest with { Access = TestAccounts.CookiePair(refreshed, AuthCookieNames.AccessToken)!, Refresh = TestAccounts.CookiePair(refreshed, AuthCookieNames.RefreshToken)! };
        }

        factory.Clock.FreezeAt(start.AddMinutes(5)); // "middle" has expired by now
        using var response = await SendAsync(HttpMethod.Get, "/api/v1/me/sessions", current.Access);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var json = await response.Content.ReadAsStringAsync();
        using var body = JsonDocument.Parse(json);
        var items = body.RootElement.EnumerateArray().ToList();
        Assert.Equal([oldest.SessionId, current.SessionId], items.Select(item => item.GetProperty("id").GetGuid()));
        Assert.Equal([false, true], items.Select(item => item.GetProperty("isCurrent").GetBoolean()));
        Assert.All(items, item => Assert.Equal(SessionFields.Order(StringComparer.Ordinal), item.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)));

        var top = items[0];
        Assert.Equal(start, top.GetProperty("createdAt").GetDateTimeOffset());
        Assert.Equal(start.AddMinutes(4).AddSeconds(-1), top.GetProperty("lastSeenAt").GetDateTimeOffset());
        Assert.Equal(start.AddMinutes(4).AddSeconds(-1).AddDays(14), top.GetProperty("expiresAt").GetDateTimeOffset());
        Assert.Equal("2001:db8::1234", top.GetProperty("ipAddress").GetString()); // shown in full to its owner
        Assert.Equal("Mozilla/5.0 <script>x</script>", top.GetProperty("userAgent").GetString()); // as received; the frontend escapes it
        AssertNoSecrets(json, account.Id);
    }

    [Fact]
    public async Task Endpoints_Anonymous_Are401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/api/v1/me/sessions", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Delete, $"/api/v1/me/sessions/{Guid.NewGuid()}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Post, "/api/v1/me/sessions/revoke-others", null)).StatusCode);
    }

    // ---- Revoke one -------------------------------------------------------------------------------------------

    [Fact]
    public async Task RevokeOne_AnotherOwnSession_EndsItAtOnce_AndKeepsTheCurrentOne()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var target = await SignInAsync(account.Email);
        var current = await SignInAsync(account.Email);

        using var response = await SendAsync(HttpMethod.Delete, $"/api/v1/me/sessions/{target.SessionId}", current.Access);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False(response.Headers.TryGetValues("Set-Cookie", out var cookies) && cookies.Any(c => c.StartsWith(AuthCookieNames.AccessToken + "=", StringComparison.Ordinal)));
        Assert.Equal("revoked_by_user", _db.Single($"SELECT revoked_reason FROM identity.sessions WHERE id = '{target.SessionId}'"));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.refresh_tokens WHERE session_id = '{target.SessionId}' AND consumed_at IS NULL"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/api/v1/me", target.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(target.Refresh)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/api/v1/me", current.Access)).StatusCode);

        var audit = _db.Rows($"SELECT outcome, actor_user_id, metadata->>'sessionId', metadata->>'current', metadata::text FROM audit.audit_logs WHERE action = 'auth.session_revoked' AND entity_id = '{account.Id}'").Single();
        Assert.Equal(["Success", account.Id.ToString(), target.SessionId.ToString(), "false"], audit[..4]);
        AssertNoSecrets(audit[4], account.Id);
    }

    [Fact]
    public async Task RevokeOne_TheCurrentSession_SignsOut_AndClearsTheCookies()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var current = await SignInAsync(account.Email);

        using var response = await SendAsync(HttpMethod.Delete, $"/api/v1/me/sessions/{current.SessionId}", $"{current.Access}; {current.Refresh}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains("expires=thu, 01 jan 1970 00:00:00 gmt", TestAccounts.CookieAttributes(response, AuthCookieNames.AccessToken));
        Assert.Contains("expires=thu, 01 jan 1970 00:00:00 gmt", TestAccounts.CookieAttributes(response, AuthCookieNames.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/api/v1/me", current.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(current.Refresh)).StatusCode);
        Assert.Equal("true", _db.Single($"SELECT metadata->>'current' FROM audit.audit_logs WHERE action = 'auth.session_revoked' AND entity_id = '{account.Id}'"));
    }

    [Fact]
    public async Task RevokeOne_AnotherUsersSession_UnknownOrAlreadyEnded_IsTheSame404_AndChangesNothing()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var current = await SignInAsync(account.Email);
        var ended = await SignInAsync(account.Email);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/api/v1/me/sessions/{ended.SessionId}", current.Access)).StatusCode);
        var stranger = await TestAccounts.CreateAsync(factory);
        var theirs = await SignInAsync(stranger.Email);

        var bodies = new List<string>();
        foreach (var id in new[] { theirs.SessionId, Guid.NewGuid(), ended.SessionId })
        {
            using var response = await SendAsync(HttpMethod.Delete, $"/api/v1/me/sessions/{id}", current.Access);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("auth.session_not_found", body.RootElement.GetProperty("code").GetString());
            bodies.Add(body.RootElement.GetProperty("title").GetString() + "|" + body.RootElement.GetProperty("detail").GetString());
        }

        Assert.Single(bodies.Distinct());
        Assert.Equal("", _db.Single($"SELECT coalesce(revoked_reason, '') FROM identity.sessions WHERE id = '{theirs.SessionId}'"));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/api/v1/me", theirs.Access)).StatusCode);
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'auth.session_revoked' AND entity_id = '{stranger.Id}'"));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Delete, "/api/v1/me/sessions/not-a-guid", current.Access)).StatusCode);
    }

    // ---- Revoke others ----------------------------------------------------------------------------------------

    [Fact]
    public async Task RevokeOthers_EndsEveryOtherOwnSession_KeepsTheCurrentOne_AndLeavesOtherUsersAlone()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var first = await SignInAsync(account.Email);
        var second = await SignInAsync(account.Email);
        var current = await SignInAsync(account.Email);
        var stranger = await TestAccounts.CreateAsync(factory);
        var theirs = await SignInAsync(stranger.Email);

        using var response = await SendAsync(HttpMethod.Post, "/api/v1/me/sessions/revoke-others", current.Access);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, (await response.Content.ReadFromJsonAsync<RevokedSessionsResponse>(InvitationTests.JsonOptions))!.RevokedSessions);
        foreach (var gone in new[] { first, second })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/api/v1/me", gone.Access)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(gone.Refresh)).StatusCode);
            Assert.Equal("revoked_by_user", _db.Single($"SELECT revoked_reason FROM identity.sessions WHERE id = '{gone.SessionId}'"));
        }

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/api/v1/me", current.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await RefreshAsync(current.Refresh)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/api/v1/me", theirs.Access)).StatusCode);

        var audit = _db.Rows($"SELECT metadata->>'keptSessionId', metadata->>'revokedSessions' FROM audit.audit_logs WHERE action = 'auth.other_sessions_revoked' AND entity_id = '{account.Id}'").Single();
        Assert.Equal([current.SessionId.ToString(), "2"], audit);

        // Again: nothing left to revoke, still audited.
        using var again = await SendAsync(HttpMethod.Post, "/api/v1/me/sessions/revoke-others", current.Access);
        Assert.Equal(0, (await again.Content.ReadFromJsonAsync<RevokedSessionsResponse>(InvitationTests.JsonOptions))!.RevokedSessions);
        Assert.Equal("2", _db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'auth.other_sessions_revoked' AND entity_id = '{account.Id}'"));
    }

    // ---- Protections ------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("DELETE")]
    [InlineData("POST")]
    public async Task WriteEndpoints_WithoutCsrf_OrWithAForeignOrigin_Are403_AndChangeNothing(string method)
    {
        var account = await TestAccounts.CreateAsync(factory);
        var target = await SignInAsync(account.Email);
        var current = await SignInAsync(account.Email);
        var path = method == "DELETE" ? $"/api/v1/me/sessions/{target.SessionId}" : "/api/v1/me/sessions/revoke-others";
        using var client = factory.CreateClient(new() { BaseAddress = TestFrontend.BaseAddress });

        using (var noCsrf = new HttpRequestMessage(new HttpMethod(method), path))
        {
            noCsrf.Headers.Add("Origin", TestFrontend.Origin);
            noCsrf.Headers.Add("Cookie", current.Access);
            using var response = await client.SendAsync(noCsrf);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Contains("auth.csrf_invalid", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        var csrf = await TestFrontend.FetchCsrfAsync(client, current.Access);
        using (var foreign = new HttpRequestMessage(new HttpMethod(method), path))
        {
            foreign.Headers.Add("Origin", "https://evil.example");
            foreign.Headers.Add("Cookie", $"{current.Access}; {csrf.Cookie}");
            foreign.Headers.Add("X-CSRF-TOKEN", csrf.RequestToken);
            using var response = await client.SendAsync(foreign);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Contains("auth.origin_invalid", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.sessions WHERE user_id = '{account.Id}' AND revoked_at IS NOT NULL"));
    }

    // ---- Concurrency ------------------------------------------------------------------------------------------

    [Fact]
    public async Task RevokeOne_RacingARefreshOfTheSameSession_NeverFails_AndAlwaysEndsWithTheFamilyDead()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var current = await SignInAsync(account.Email);
        for (var round = 0; round < 8; round++)
        {
            var target = await SignInAsync(account.Email);

            var responses = await Task.WhenAll(
                Task.Run(() => SendAsync(HttpMethod.Delete, $"/api/v1/me/sessions/{target.SessionId}", current.Access)),
                Task.Run(() => RefreshAsync(target.Refresh)));

            Assert.DoesNotContain(responses, r => (int)r.StatusCode >= 500);
            Assert.Equal(HttpStatusCode.NoContent, responses[0].StatusCode);
            Assert.Equal("revoked_by_user", _db.Single($"SELECT revoked_reason FROM identity.sessions WHERE id = '{target.SessionId}'"));
            Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.refresh_tokens WHERE session_id = '{target.SessionId}' AND consumed_at IS NULL"));
        }
    }

    [Fact]
    public async Task RevokeOthers_RacingRefreshesAndRevokeOthersFromAnotherSession_NeverFails_AndLeavesNoLiveToken()
    {
        for (var round = 0; round < 5; round++)
        {
            var account = await TestAccounts.CreateAsync(factory);
            var sessions = new List<SignedIn>();
            for (var i = 0; i < 4; i++)
            {
                sessions.Add(await SignInAsync(account.Email));
            }

            var responses = await Task.WhenAll(
                Task.Run(() => SendAsync(HttpMethod.Post, "/api/v1/me/sessions/revoke-others", sessions[0].Access)),
                Task.Run(() => SendAsync(HttpMethod.Post, "/api/v1/me/sessions/revoke-others", sessions[1].Access)),
                Task.Run(() => RefreshAsync(sessions[2].Refresh)),
                Task.Run(() => RefreshAsync(sessions[3].Refresh)));

            Assert.DoesNotContain(responses, r => (int)r.StatusCode >= 500);

            // Sessions 2 and 3 were revoked by at least one of the two requests, whatever the refreshes did.
            foreach (var gone in sessions.Skip(2))
            {
                Assert.Equal("revoked_by_user", _db.Single($"SELECT revoked_reason FROM identity.sessions WHERE id = '{gone.SessionId}'"));
                Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.refresh_tokens WHERE session_id = '{gone.SessionId}' AND consumed_at IS NULL"));
            }

            // Every revoked session has no live refresh token.
            Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.refresh_tokens t JOIN identity.sessions s ON s.id = t.session_id WHERE s.user_id = '{account.Id}' AND s.revoked_at IS NOT NULL AND t.consumed_at IS NULL"));
        }
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------

    private sealed record SignedIn(string Access, string Refresh, Guid SessionId);

    private void AssertNoSecrets(string json, Guid userId)
    {
        foreach (var name in new[] { "stamp", "hash", "token", "mfa", "refresh", "password", "revoked" })
        {
            Assert.DoesNotContain(name, json, StringComparison.OrdinalIgnoreCase);
        }

        foreach (var secret in _db.Column($"SELECT encode(security_stamp_hash, 'hex') FROM identity.sessions WHERE user_id = '{userId}'")
                     .Concat(_db.Column($"SELECT encode(t.token_hash, 'hex') FROM identity.refresh_tokens t JOIN identity.sessions s ON s.id = t.session_id WHERE s.user_id = '{userId}'"))
                     .Append(_db.Single($"SELECT security_stamp FROM identity.users WHERE id = '{userId}'")))
        {
            Assert.DoesNotContain(secret, json, StringComparison.OrdinalIgnoreCase);
        }
    }

    private async Task<SignedIn> SignInAsync(string email)
    {
        using var client = factory.CreateBrowserClient();
        using var response = await TestAccounts.LoginAsync(client, email, TestAccounts.Password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = (await response.Content.ReadFromJsonAsync<MeResponse>())!;
        return new SignedIn(TestAccounts.CookiePair(response, AuthCookieNames.AccessToken)!, TestAccounts.CookiePair(response, AuthCookieNames.RefreshToken)!, me.Session.Id);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? cookies)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add("Accept-Language", "en");
        if (cookies is not null)
        {
            request.Headers.Add("Cookie", cookies);
        }

        return await client.SendAsync(request);
    }

    private Task<HttpResponseMessage> RefreshAsync(string refreshCookie) => SendAsync(HttpMethod.Post, "/api/v1/auth/refresh", refreshCookie);
}
