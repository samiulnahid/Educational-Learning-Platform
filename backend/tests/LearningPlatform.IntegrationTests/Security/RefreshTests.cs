using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Own container for the refresh tests.</summary>
public sealed class RefreshApiFactory : AuthApiFactory;

/// <summary>
/// S1.3e: <c>POST /api/v1/auth/refresh</c> against a disposable database: rotation, sliding expiry,
/// the reuse-grace answer, replay detection (whole family revoked), concurrency and invalid sessions.
/// Times come from the injected clock; boundary tests freeze it at whole seconds.
/// </summary>
public sealed class RefreshTests(RefreshApiFactory factory) : IClassFixture<RefreshApiFactory>, IDisposable
{
    private const string MePath = "/api/v1/test-auth/me";
    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    public void Dispose() => factory.Clock.Reset();

    [Fact]
    public async Task Refresh_RotatesTheToken_LinksIt_AndSlidesTheSession()
    {
        var start = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(start);
        var signedIn = await SignInAsync();
        factory.Clock.FreezeAt(start.AddHours(3));

        var response = await RefreshAsync(signedIn.RefreshCookie);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
        var newAccess = TestAccounts.CookiePair(response, AuthCookieNames.AccessToken)!;
        var newRefresh = TestAccounts.CookiePair(response, AuthCookieNames.RefreshToken)!;
        Assert.NotEqual(signedIn.AccessCookie, newAccess);
        Assert.NotEqual(signedIn.RefreshCookie, newRefresh);
        Assert.Equal(["httponly", "max-age=900", "path=/", "samesite=lax", "secure"], TestAccounts.CookieAttributes(response, AuthCookieNames.AccessToken).Order());
        Assert.Equal(["httponly", "max-age=1209600", "path=/api/v1/auth", "samesite=strict", "secure"], TestAccounts.CookieAttributes(response, AuthCookieNames.RefreshToken).Order());

        // The consumed token points to its replacement; only hashes are stored.
        var oldHash = HashOf(signedIn.RefreshCookie);
        var newHash = HashOf(newRefresh);
        var old = _db.Rows($"SELECT consumed_at, replaced_by_id FROM identity.refresh_tokens WHERE encode(token_hash, 'hex') = '{oldHash}'").Single();
        Assert.Equal(start.AddHours(3), DateTimeOffset.Parse(old[0], System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(old[1], _db.Single($"SELECT id FROM identity.refresh_tokens WHERE encode(token_hash, 'hex') = '{newHash}' AND consumed_at IS NULL AND session_id = '{signedIn.SessionId}'"));

        // Sliding 14 days from this refresh, for the session and the new token alike.
        var expected = start.AddHours(3).AddDays(14);
        Assert.Equal(expected, _db.Instant($"SELECT expires_at FROM identity.sessions WHERE id = '{signedIn.SessionId}'"));
        Assert.Equal(start.AddHours(3), _db.Instant($"SELECT last_seen_at FROM identity.sessions WHERE id = '{signedIn.SessionId}'"));
        Assert.Equal(expected, _db.Instant($"SELECT expires_at FROM identity.refresh_tokens WHERE encode(token_hash, 'hex') = '{newHash}'"));

        // The new access token belongs to the same session.
        var me = await (await GetAsync(MePath, newAccess)).Content.ReadFromJsonAsync<AuthProbeResponse>();
        Assert.Equal(signedIn.SessionId, me!.SessionId);
    }

    [Fact]
    public async Task Refresh_AfterTheAccessTokenExpired_UsesOnlyTheRefreshCookie()
    {
        var signedIn = await SignInAsync();
        factory.Clock.Advance(TimeSpan.FromMinutes(20));

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(MePath, signedIn.AccessCookie)).StatusCode);
        var response = await RefreshAsync(signedIn.RefreshCookie);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(MePath, TestAccounts.CookiePair(response, AuthCookieNames.AccessToken)!)).StatusCode);
    }

    [Fact]
    public async Task RefreshToken_IsAcceptedOnlyFromTheCookie()
    {
        var signedIn = await SignInAsync();
        var value = signedIn.RefreshCookie.Split('=', 2)[1];
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh")
        {
            Content = JsonContent.Create(new { refreshToken = value }),
        };
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + value);

        var response = await client.SendAsync(request);

        await AssertSessionInvalidAsync(response);
        Assert.Equal("<null>", _db.Single($"SELECT coalesce(consumed_at::text, '<null>') FROM identity.refresh_tokens WHERE encode(token_hash, 'hex') = '{HashOf(signedIn.RefreshCookie)}'"));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("garbage")]
    [InlineData("unknown")]
    public async Task UnusableTokens_Return401_AndClearTheCookies(string kind)
    {
        var cookie = kind switch
        {
            "missing" => null,
            "garbage" => $"{AuthCookieNames.RefreshToken}=not-a-token",
            _ => $"{AuthCookieNames.RefreshToken}={Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_')}",
        };

        await AssertSessionInvalidAsync(await RefreshAsync(cookie));
    }

    [Fact]
    public async Task ExpiredToken_Returns401()
    {
        var signedIn = await SignInAsync();
        factory.Clock.Advance(TimeSpan.FromDays(14) + TimeSpan.FromSeconds(1));

        await AssertSessionInvalidAsync(await RefreshAsync(signedIn.RefreshCookie));
    }

    [Fact]
    public async Task RevokedSession_Returns401_AndIssuesNothing()
    {
        var signedIn = await SignInAsync();
        await TestSessions.RevokeAsync(factory, signedIn.SessionId);

        await AssertSessionInvalidAsync(await RefreshAsync(signedIn.RefreshCookie));
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.refresh_tokens WHERE session_id = '{signedIn.SessionId}'"));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.refresh_tokens WHERE session_id = '{signedIn.SessionId}' AND consumed_at IS NULL"));
    }

    [Theory]
    [InlineData("stamp", "security_stamp_changed")]
    [InlineData("disabled", "account_inactive")]
    [InlineData("deleted", "account_inactive")]
    public async Task AccountChanges_RevokeTheSessionOnRefresh(string change, string reason)
    {
        var signedIn = await SignInAsync();
        _db.Execute(change switch
        {
            "stamp" => $"UPDATE identity.users SET security_stamp = 'changed-{Guid.NewGuid():N}' WHERE id = '{signedIn.UserId}'",
            "disabled" => $"UPDATE identity.users SET status = 'Disabled' WHERE id = '{signedIn.UserId}'",
            _ => $"UPDATE identity.users SET is_deleted = true, deleted_at = now() WHERE id = '{signedIn.UserId}'",
        });

        await AssertSessionInvalidAsync(await RefreshAsync(signedIn.RefreshCookie));
        Assert.Equal(reason, _db.Single($"SELECT revoked_reason FROM identity.sessions WHERE id = '{signedIn.SessionId}'"));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.refresh_tokens WHERE session_id = '{signedIn.SessionId}' AND consumed_at IS NULL"));
    }

    [Fact]
    public async Task ParallelRefreshes_OneSucceeds_TheOthersGet409_AndNothingIsRevoked()
    {
        var signedIn = await SignInAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => RefreshAsync(signedIn.RefreshCookie))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
        var conflicts = responses.Where(r => r.StatusCode == HttpStatusCode.Conflict).ToList();
        Assert.Equal(5, conflicts.Count);
        foreach (var conflict in conflicts)
        {
            Assert.Equal("auth.refresh_in_progress", await CodeAsync(conflict));
            Assert.False(conflict.Headers.Contains("Set-Cookie"), "a 409 changes no cookies");
        }

        Assert.Equal("2", _db.Single($"SELECT count(*) FROM identity.refresh_tokens WHERE session_id = '{signedIn.SessionId}'"));
        Assert.Equal("<null>", _db.Single($"SELECT coalesce(revoked_at::text, '<null>') FROM identity.sessions WHERE id = '{signedIn.SessionId}'"));
        var winner = responses.Single(r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(HttpStatusCode.NoContent, (await RefreshAsync(TestAccounts.CookiePair(winner, AuthCookieNames.RefreshToken))).StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5_000)]
    [InlineData(10_000)]
    public async Task ImmediatePredecessor_WithinTheGracePeriod_Returns409_AndChangesNothing(int millisecondsLater)
    {
        var start = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(start);
        var signedIn = await SignInAsync();
        var rotated = await RefreshAsync(signedIn.RefreshCookie);
        var current = TestAccounts.CookiePair(rotated, AuthCookieNames.RefreshToken)!;
        factory.Clock.FreezeAt(start.AddMilliseconds(millisecondsLater));

        var response = await RefreshAsync(signedIn.RefreshCookie);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("auth.refresh_in_progress", await CodeAsync(response));
        Assert.Equal("2", _db.Single($"SELECT count(*) FROM identity.refresh_tokens WHERE session_id = '{signedIn.SessionId}'"));
        Assert.Equal(HttpStatusCode.NoContent, (await RefreshAsync(current)).StatusCode); // the current token still works
    }

    [Theory]
    [InlineData(10_001)]
    [InlineData(60_000)]
    public async Task ImmediatePredecessor_AfterTheGracePeriod_IsAReplay_AndRevokesTheFamily(int millisecondsLater)
    {
        var start = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(start);
        var signedIn = await SignInAsync();
        var current = TestAccounts.CookiePair(await RefreshAsync(signedIn.RefreshCookie), AuthCookieNames.RefreshToken)!;
        factory.Clock.FreezeAt(start.AddMilliseconds(millisecondsLater));

        await AssertSessionInvalidAsync(await RefreshAsync(signedIn.RefreshCookie));

        AssertFamilyRevokedForReuse(signedIn, "outside_grace");
        await AssertSessionInvalidAsync(await RefreshAsync(current)); // the thief's (or owner's) current token is dead too
    }

    [Fact]
    public async Task OlderToken_EvenWithinTheGracePeriod_IsAReplay_AndRevokesTheFamily()
    {
        var start = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(start);
        var signedIn = await SignInAsync();
        var second = TestAccounts.CookiePair(await RefreshAsync(signedIn.RefreshCookie), AuthCookieNames.RefreshToken)!;
        factory.Clock.FreezeAt(start.AddSeconds(1));
        var third = TestAccounts.CookiePair(await RefreshAsync(second), AuthCookieNames.RefreshToken)!;
        factory.Clock.FreezeAt(start.AddSeconds(2));

        await AssertSessionInvalidAsync(await RefreshAsync(signedIn.RefreshCookie)); // two generations old, 2 s later

        AssertFamilyRevokedForReuse(signedIn, "older_token");
        await AssertSessionInvalidAsync(await RefreshAsync(third));
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(MePath, signedIn.AccessCookie)).StatusCode);
    }

    [Fact]
    public async Task ReplayOfARevokedFamily_IsNotAuditedTwice()
    {
        var start = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(start);
        var signedIn = await SignInAsync();
        await RefreshAsync(signedIn.RefreshCookie);
        factory.Clock.FreezeAt(start.AddMinutes(1));

        await RefreshAsync(signedIn.RefreshCookie);
        await RefreshAsync(signedIn.RefreshCookie);

        Assert.Single(_db.Column($"SELECT 1 FROM audit.audit_logs WHERE action = 'auth.refresh_token_reused' AND metadata->>'sessionId' = '{signedIn.SessionId}'"));
    }

    [Fact]
    public async Task Refresh_RequiresOriginAndCsrfToken()
    {
        var signedIn = await SignInAsync();
        using var raw = factory.CreateDefaultClient(TestFrontend.BaseAddress);
        using var noToken = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        noToken.Headers.Add("Origin", TestFrontend.Origin);
        noToken.Headers.Add("Cookie", signedIn.RefreshCookie);
        using var foreign = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        foreign.Headers.Add("Origin", "https://evil.test");
        foreign.Headers.Add("Cookie", signedIn.RefreshCookie);

        Assert.Equal("auth.csrf_invalid", await CodeAsync(await raw.SendAsync(noToken)));
        Assert.Equal("auth.origin_invalid", await CodeAsync(await raw.SendAsync(foreign)));
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.refresh_tokens WHERE session_id = '{signedIn.SessionId}' AND consumed_at IS NULL"));
    }

    [Fact]
    public async Task AuditAndResponses_NeverContainTokenValues()
    {
        var start = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(start);
        var signedIn = await SignInAsync();
        var rotated = await RefreshAsync(signedIn.RefreshCookie);
        factory.Clock.FreezeAt(start.AddMinutes(5));
        var replay = await RefreshAsync(signedIn.RefreshCookie);
        var secrets = new[]
        {
            signedIn.RefreshCookie.Split('=', 2)[1],
            signedIn.AccessCookie.Split('=', 2)[1],
            TestAccounts.CookiePair(rotated, AuthCookieNames.RefreshToken)!.Split('=', 2)[1],
            TestAccounts.CookiePair(rotated, AuthCookieNames.AccessToken)!.Split('=', 2)[1],
        };

        var stored = string.Join('\n', _db.Column("SELECT coalesce(changes::text, '') || coalesce(metadata::text, '') || coalesce(user_agent, '') FROM audit.audit_logs"));
        var body = await replay.Content.ReadAsStringAsync();
        Assert.All(secrets, secret =>
        {
            Assert.DoesNotContain(secret, stored, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, body, StringComparison.Ordinal);
        });
    }

    private void AssertFamilyRevokedForReuse(SignedInSession signedIn, string reuseKind)
    {
        Assert.Equal("refresh_token_reuse", _db.Single($"SELECT revoked_reason FROM identity.sessions WHERE id = '{signedIn.SessionId}'"));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.refresh_tokens WHERE session_id = '{signedIn.SessionId}' AND consumed_at IS NULL"));
        var audit = _db.Rows($"SELECT outcome, entity_id, metadata->>'reason' FROM audit.audit_logs WHERE action = 'auth.refresh_token_reused' AND metadata->>'sessionId' = '{signedIn.SessionId}'").Single();
        Assert.Equal(("Failure", signedIn.UserId.ToString(), reuseKind), (audit[0], audit[1], audit[2]));
    }

    private static async Task AssertSessionInvalidAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("auth.session_invalid", await CodeAsync(response));
        AssertCookiesCleared(response);
    }

    internal static void AssertCookiesCleared(HttpResponseMessage response)
    {
        foreach (var (name, path, sameSite) in new[] { (AuthCookieNames.AccessToken, "path=/", "samesite=lax"), (AuthCookieNames.RefreshToken, "path=/api/v1/auth", "samesite=strict") })
        {
            Assert.Equal($"{name}=", TestAccounts.CookiePair(response, name));
            var attributes = TestAccounts.CookieAttributes(response, name);
            Assert.Contains(attributes, a => a.StartsWith("expires=thu, 01 jan 1970", StringComparison.Ordinal));
            Assert.Contains(path, attributes);
            Assert.Contains(sameSite, attributes);
            Assert.Contains("httponly", attributes);
            Assert.Contains("secure", attributes);
        }
    }

    internal static string HashOf(string refreshCookie)
    {
        var value = refreshCookie.Split('=', 2)[1].Replace('-', '+').Replace('_', '/');
        return Convert.ToHexStringLower(SHA256.HashData(Convert.FromBase64String(value.PadRight(value.Length + ((4 - (value.Length % 4)) % 4), '='))));
    }

    private async Task<SignedInSession> SignInAsync()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.Student);
        using var client = factory.CreateBrowserClient();
        var response = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = (await response.Content.ReadFromJsonAsync<MeResponse>())!;
        return new SignedInSession(
            account.Id,
            me.Session.Id,
            TestAccounts.CookiePair(response, AuthCookieNames.AccessToken)!,
            TestAccounts.CookiePair(response, AuthCookieNames.RefreshToken)!);
    }

    private async Task<HttpResponseMessage> RefreshAsync(string? refreshCookie)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        if (refreshCookie is not null)
        {
            request.Headers.Add("Cookie", refreshCookie);
        }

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

    internal sealed record SignedInSession(Guid UserId, Guid SessionId, string AccessCookie, string RefreshCookie);
}
