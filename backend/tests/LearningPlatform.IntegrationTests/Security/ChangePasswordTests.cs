using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Own container for the change-password tests.</summary>
public sealed class ChangePasswordApiFactory : AuthApiFactory;

/// <summary>The same host with the approved per-user limit (5 per 15 minutes).</summary>
public sealed class ChangePasswordLimitApiFactory : AuthApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("RateLimiting:PasswordChange:PermitLimit", "5");
    }
}

/// <summary>
/// S1.6c: <c>PUT /api/v1/me/password</c> against a disposable database: success (new password and stamp, reset links
/// superseded, invitation and verification links kept, every session revoked, a new session and cookies), the generic
/// wrong-password answer with lockout accounting, policy rejection rolling back, CSRF/Origin, and races with refresh,
/// another password change, reset, a status change and sign-in.
/// </summary>
public sealed class ChangePasswordTests(ChangePasswordApiFactory factory) : IClassFixture<ChangePasswordApiFactory>, IDisposable
{
    private const string NewPassword = "a-brand-new-password-77";
    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    public void Dispose() => factory.Clock.Reset();

    [Fact]
    public async Task Success_ReplacesPasswordAndStamp_RotatesTheSession_EndsEveryOtherOne_AndIssuesNewCookies()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var current = await SignInAsync(account.Email);
        var other = await SignInAsync(account.Email);
        var third = await SignInAsync(account.Email);
        await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);
        await IssueAsync(account.Id, AccountTokenPurpose.Invitation);
        await IssueAsync(account.Id, AccountTokenPurpose.EmailVerification);
        var (hashBefore, stampBefore) = Secrets(account.Id);

        using var response = await ChangeAsync(current, TestAccounts.Password, NewPassword);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        var newAccess = TestAccounts.CookiePair(response, AuthCookieNames.AccessToken)!;
        var newRefresh = TestAccounts.CookiePair(response, AuthCookieNames.RefreshToken)!;
        Assert.Equal(["httponly", "max-age=900", "path=/", "samesite=lax", "secure"], TestAccounts.CookieAttributes(response, AuthCookieNames.AccessToken).Order());
        Assert.Equal(["httponly", "max-age=1209600", "path=/api/v1/auth", "samesite=strict", "secure"], TestAccounts.CookieAttributes(response, AuthCookieNames.RefreshToken).Order());

        var (hashAfter, stampAfter) = Secrets(account.Id);
        Assert.NotEqual(hashBefore, hashAfter);
        Assert.NotEqual(stampBefore, stampAfter);

        // Every old session (the current one included) ended; exactly one new active session.
        Assert.Equal(
            ["password_changed", "password_changed", "password_changed"],
            _db.Column($"SELECT revoked_reason FROM identity.sessions WHERE id IN ('{current.SessionId}', '{other.SessionId}', '{third.SessionId}')"));
        var active = _db.Column($"SELECT id FROM identity.sessions WHERE user_id = '{account.Id}' AND revoked_at IS NULL");
        var newSessionId = Guid.Parse(Assert.Single(active));
        foreach (var old in new[] { current, other, third })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/api/v1/me", old.Access)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Post, "/api/v1/auth/refresh", old.Refresh)).StatusCode);
        }

        // The new cookies work under the new stamp.
        using (var me = await SendAsync(HttpMethod.Get, "/api/v1/me", newAccess))
        {
            Assert.Equal(HttpStatusCode.OK, me.StatusCode);
            Assert.Equal(newSessionId, (await me.Content.ReadFromJsonAsync<MeResponse>())!.Session.Id);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, "/api/v1/auth/refresh", newRefresh)).StatusCode);

        // Reset links superseded; invitation and verification links kept.
        Assert.Equal(
            ["EmailVerification:open", "Invitation:open", "PasswordReset:consumed"],
            _db.Column($"SELECT purpose || ':' || CASE WHEN consumed_at IS NULL THEN 'open' ELSE 'consumed' END FROM identity.account_tokens WHERE user_id = '{account.Id}' ORDER BY purpose"));

        Assert.Equal(HttpStatusCode.Unauthorized, (await TestAccounts.LoginAsync(factory.CreateBrowserClient(), account.Email, TestAccounts.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await TestAccounts.LoginAsync(factory.CreateBrowserClient(), account.Email, NewPassword)).StatusCode);

        var audit = _db.Rows($"SELECT outcome, actor_user_id, metadata->>'revokedSessions', metadata->>'replacedSessionId', metadata->>'newSessionId', metadata->>'superseded', metadata::text FROM audit.audit_logs WHERE action = 'auth.password_changed' AND entity_id = '{account.Id}'").Single();
        Assert.Equal(["Success", account.Id.ToString(), "3", current.SessionId.ToString(), newSessionId.ToString(), "1"], audit[..6]);
        foreach (var secret in new[] { TestAccounts.Password, NewPassword, hashAfter, stampAfter, newAccess.Split('=')[1], newRefresh.Split('=')[1], "password_hash", "token_hash" })
        {
            Assert.DoesNotContain(secret, audit[6], StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task WrongCurrentPassword_IsAGeneric400_CountsTowardTheLockout_AndChangesNothingElse()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var session = await SignInAsync(account.Email);
        await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);
        var before = Secrets(account.Id);

        using var response = await ChangeAsync(session, "not-the-current-password", NewPassword);

        var body = await AssertIncorrectAsync(response);
        Assert.Equal("1", _db.Single($"SELECT access_failed_count FROM identity.users WHERE id = '{account.Id}'"));
        Assert.Equal(before, Secrets(account.Id));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/api/v1/me", session.Access)).StatusCode);
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{account.Id}' AND consumed_at IS NULL"));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'auth.password_changed' AND entity_id = '{account.Id}'"));

        // Four more failures lock the account; afterwards even the right password gets the same answer.
        for (var i = 0; i < 4; i++)
        {
            await AssertIncorrectAsync(await ChangeAsync(session, "still-not-the-password", NewPassword));
        }

        Assert.Equal("t", _db.Single($"SELECT CASE WHEN lockout_end > now() THEN 't' ELSE 'f' END FROM identity.users WHERE id = '{account.Id}'"));
        Assert.Equal("failed_password_changes", _db.Single($"SELECT metadata->>'source' FROM audit.audit_logs WHERE action = 'auth.lockout' AND entity_id = '{account.Id}'"));
        Assert.Equal(body, await AssertIncorrectAsync(await ChangeAsync(session, TestAccounts.Password, NewPassword)));
        Assert.Equal(before, Secrets(account.Id));
        Assert.Equal(HttpStatusCode.Unauthorized, (await TestAccounts.LoginAsync(factory.CreateBrowserClient(), account.Email, TestAccounts.Password)).StatusCode);
    }

    [Fact]
    public async Task RejectedNewPassword_Is400OnNewPassword_AndRollsBackEverything_IncludingTheFailureCountReset()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var session = await SignInAsync(account.Email);
        await AssertIncorrectAsync(await ChangeAsync(session, "wrong-once-already", NewPassword));
        var before = Secrets(account.Id);

        using var response = await ChangeAsync(session, TestAccounts.Password, "too-short");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using (var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
        {
            Assert.Equal("validation.failed", body.RootElement.GetProperty("code").GetString());
            Assert.True(body.RootElement.GetProperty("errors").TryGetProperty("newPassword", out _));
        }

        Assert.Equal(before, Secrets(account.Id));
        Assert.Equal("1", _db.Single($"SELECT access_failed_count FROM identity.users WHERE id = '{account.Id}'"));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/api/v1/me", session.Access)).StatusCode);
    }

    [Theory]
    [InlineData("""{"currentPassword":"","newPassword":"a-good-password-1"}""", "currentPassword")]
    [InlineData("""{"currentPassword":"x","newPassword":""}""", "newPassword")]
    public async Task InvalidShape_Is400(string json, string field)
    {
        var account = await TestAccounts.CreateAsync(factory);
        var session = await SignInAsync(account.Email);

        using var response = await SendAsync(HttpMethod.Put, "/api/v1/me/password", session.Access, new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(body.RootElement.GetProperty("errors").TryGetProperty(field, out _));
    }

    [Fact]
    public async Task Anonymous_Is401_AndCsrfAndOriginAreEnforced()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Put, "/api/v1/me/password", null, JsonContent.Create(new ChangePasswordRequest("x", NewPassword)))).StatusCode);

        var account = await TestAccounts.CreateAsync(factory);
        var session = await SignInAsync(account.Email);
        using var client = factory.CreateClient(new() { BaseAddress = TestFrontend.BaseAddress });
        using (var noCsrf = new HttpRequestMessage(HttpMethod.Put, "/api/v1/me/password") { Content = JsonContent.Create(new ChangePasswordRequest(TestAccounts.Password, NewPassword)) })
        {
            noCsrf.Headers.Add("Origin", TestFrontend.Origin);
            noCsrf.Headers.Add("Cookie", session.Access);
            using var response = await client.SendAsync(noCsrf);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Contains("auth.csrf_invalid", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        var csrf = await TestFrontend.FetchCsrfAsync(client, session.Access);
        using (var foreign = new HttpRequestMessage(HttpMethod.Put, "/api/v1/me/password") { Content = JsonContent.Create(new ChangePasswordRequest(TestAccounts.Password, NewPassword)) })
        {
            foreign.Headers.Add("Origin", "https://evil.example");
            foreign.Headers.Add("Cookie", $"{session.Access}; {csrf.Cookie}");
            foreign.Headers.Add("X-CSRF-TOKEN", csrf.RequestToken);
            using var response = await client.SendAsync(foreign);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Contains("auth.origin_invalid", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        Assert.Equal(HttpStatusCode.OK, (await TestAccounts.LoginAsync(factory.CreateBrowserClient(), account.Email, TestAccounts.Password)).StatusCode);
    }

    // ---- Concurrency ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Change_RacingRefreshesOfItsOwnAndAnotherSession_NeverFails_AndLeavesOnlyTheNewSession()
    {
        for (var round = 0; round < 6; round++)
        {
            var account = await TestAccounts.CreateAsync(factory);
            var current = await SignInAsync(account.Email);
            var other = await SignInAsync(account.Email);

            var responses = await Task.WhenAll(
                Task.Run(() => ChangeAsync(current, TestAccounts.Password, NewPassword)),
                Task.Run(() => SendAsync(HttpMethod.Post, "/api/v1/auth/refresh", current.Refresh)),
                Task.Run(() => SendAsync(HttpMethod.Post, "/api/v1/auth/refresh", other.Refresh)));

            Assert.DoesNotContain(responses, r => (int)r.StatusCode >= 500);
            Assert.Equal(HttpStatusCode.NoContent, responses[0].StatusCode);
            var newAccess = TestAccounts.CookiePair(responses[0], AuthCookieNames.AccessToken)!;
            var active = Assert.Single(_db.Column($"SELECT id FROM identity.sessions WHERE user_id = '{account.Id}' AND revoked_at IS NULL AND expires_at > now()"));
            Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.refresh_tokens t JOIN identity.sessions s ON s.id = t.session_id WHERE s.user_id = '{account.Id}' AND t.consumed_at IS NULL"));
            Assert.Equal(active, _db.Single($"SELECT s.id FROM identity.refresh_tokens t JOIN identity.sessions s ON s.id = t.session_id WHERE s.user_id = '{account.Id}' AND t.consumed_at IS NULL"));
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/api/v1/me", newAccess)).StatusCode);
        }
    }

    [Fact]
    public async Task TwoChangesAtOnce_FromTheSameSession_ExactlyOneWins_TheOtherSeesAnEndedSession()
    {
        for (var round = 0; round < 4; round++)
        {
            var account = await TestAccounts.CreateAsync(factory);
            var session = await SignInAsync(account.Email);
            string[] passwords = ["first-new-password-11", "second-new-password-22"];

            var responses = await Task.WhenAll(passwords.Select(p => Task.Run(() => ChangeAsync(session, TestAccounts.Password, p))));

            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
            var loser = Assert.Single(responses, r => r.StatusCode != HttpStatusCode.NoContent);
            Assert.Equal(HttpStatusCode.Unauthorized, loser.StatusCode);
            Assert.Contains("auth.session_invalid", await loser.Content.ReadAsStringAsync(), StringComparison.Ordinal);
            var winner = passwords[Array.FindIndex(responses, r => r.StatusCode == HttpStatusCode.NoContent)];
            Assert.Equal(HttpStatusCode.OK, (await TestAccounts.LoginAsync(factory.CreateBrowserClient(), account.Email, winner)).StatusCode);
            Assert.Equal("0", _db.Single($"SELECT access_failed_count FROM identity.users WHERE id = '{account.Id}'"));
        }
    }

    [Fact]
    public async Task Change_RacingResetSignInAndASuspension_NeverFails_AndEndsWithNoLiveSession()
    {
        var admin = await TestSessions.CreateAsync(factory);
        for (var round = 0; round < 6; round++)
        {
            var account = await TestAccounts.CreateAsync(factory);
            var session = await SignInAsync(account.Email);
            var reset = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);

            var responses = await Task.WhenAll(
                Task.Run(() => ChangeAsync(session, TestAccounts.Password, NewPassword)),
                Task.Run(() => SendAsync(HttpMethod.Post, "/api/v1/auth/reset-password", null, JsonContent.Create(new ResetPasswordRequest(reset, "reset-chosen-password-9")))),
                Task.Run(() => TestAccounts.LoginAsync(factory.CreateBrowserClient(), account.Email, TestAccounts.Password)),
                Task.Run(() => SendAsync(HttpMethod.Post, $"/api/v1/users/{account.Id}/status", admin.Cookie, JsonContent.Create(new ChangeUserStatusRequest("Suspended", $"Round {round}", null)))));

            Assert.DoesNotContain(responses, r => (int)r.StatusCode >= 500);
            Assert.Equal(HttpStatusCode.OK, responses[3].StatusCode);
            Assert.Equal("Suspended", _db.Single($"SELECT status FROM identity.users WHERE id = '{account.Id}'"));
            Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.sessions WHERE user_id = '{account.Id}' AND revoked_at IS NULL AND expires_at > now()"));
            Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.refresh_tokens t JOIN identity.sessions s ON s.id = t.session_id WHERE s.user_id = '{account.Id}' AND t.consumed_at IS NULL"));
            Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{account.Id}' AND consumed_at IS NULL"));
        }
    }

    [Fact]
    public async Task Change_RacingRevokeOthersFromAnotherSession_NeverDeadlocks()
    {
        // Three sessions: the password change runs on the middle one, revoke-others on the newest, so the two
        // requests want the same session rows; both must take them in the same (id) order.
        for (var round = 0; round < 15; round++)
        {
            var account = await TestAccounts.CreateAsync(factory);
            var oldest = await SignInAsync(account.Email);
            var middle = await SignInAsync(account.Email);
            var newest = await SignInAsync(account.Email);

            var responses = await Task.WhenAll(
                Task.Run(() => ChangeAsync(middle, TestAccounts.Password, NewPassword)),
                Task.Run(() => SendAsync(HttpMethod.Post, "/api/v1/me/sessions/revoke-others", newest.Access)));

            foreach (var response in responses)
            {
                Assert.True((int)response.StatusCode < 500, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
            }

            // Either the change ran first (every old session ended), or revoke-others did (the change then found its
            // session ended: 401, and only the session that asked for revoke-others is left).
            var stillActive = _db.Column($"SELECT id FROM identity.sessions WHERE id IN ('{oldest.SessionId}', '{middle.SessionId}', '{newest.SessionId}') AND revoked_at IS NULL");
            if (responses[0].StatusCode == HttpStatusCode.NoContent)
            {
                Assert.Empty(stillActive);
            }
            else
            {
                Assert.Equal(HttpStatusCode.Unauthorized, responses[0].StatusCode);
                Assert.Equal([newest.SessionId.ToString()], stillActive);
            }
        }
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------

    private sealed record SignedIn(string Access, string Refresh, Guid SessionId);

    private (string Hash, string Stamp) Secrets(Guid userId)
    {
        var row = _db.Rows($"SELECT password_hash, security_stamp FROM identity.users WHERE id = '{userId}'").Single();
        return (row[0], row[1]);
    }

    private static async Task<string> AssertIncorrectAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("auth.password_incorrect", body.RootElement.GetProperty("code").GetString());
        Assert.False(body.RootElement.TryGetProperty("errors", out _));
        return body.RootElement.GetProperty("title").GetString() + "|" + body.RootElement.GetProperty("detail").GetString();
    }

    private async Task<SignedIn> SignInAsync(string email)
    {
        using var client = factory.CreateBrowserClient();
        using var response = await TestAccounts.LoginAsync(client, email, TestAccounts.Password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = (await response.Content.ReadFromJsonAsync<MeResponse>())!;
        return new SignedIn(TestAccounts.CookiePair(response, AuthCookieNames.AccessToken)!, TestAccounts.CookiePair(response, AuthCookieNames.RefreshToken)!, me.Session.Id);
    }

    private Task<HttpResponseMessage> ChangeAsync(SignedIn session, string current, string next) =>
        SendAsync(HttpMethod.Put, "/api/v1/me/password", $"{session.Access}; {session.Refresh}", JsonContent.Create(new ChangePasswordRequest(current, next)));

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? cookies, HttpContent? content = null)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(method, path) { Content = content };
        request.Headers.Add("Accept-Language", "en");
        if (cookies is not null)
        {
            request.Headers.Add("Cookie", cookies);
        }

        return await client.SendAsync(request);
    }

    private async Task<string> IssueAsync(Guid userId, AccountTokenPurpose purpose)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IAccountTokenStore>();
        var issued = await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteWithOutcomeAsync(async ct =>
            TransactionOutcome<IssuedAccountToken>.Commit(await store.IssueAsync(userId, purpose, ct)));
        return issued.Value;
    }
}

/// <summary>S1.6c: five password-change attempts per user per 15 minutes; the sixth is <c>429</c> even with the right password.</summary>
public sealed class ChangePasswordLimitTests(ChangePasswordLimitApiFactory factory) : IClassFixture<ChangePasswordLimitApiFactory>
{
    [Fact]
    public async Task FivePerUser_ThenAnswers429_OtherUsersUnaffected()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var session = await SignInAsync(account.Email);
        for (var i = 0; i < 5; i++)
        {
            // The right current password but a rejected new one: counts for the limit, not for the lockout.
            Assert.Equal(HttpStatusCode.BadRequest, (await ChangeAsync(session, TestAccounts.Password, "short")).StatusCode);
        }

        using var rejected = await ChangeAsync(session, TestAccounts.Password, "a-valid-new-password-5");

        await PasswordResetIpLimitTests.AssertRateLimitedAsync(rejected);
        Assert.Equal("0", new TestDatabase(factory.PostgresConnectionString).Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'auth.password_changed' AND entity_id = '{account.Id}'"));

        var other = await TestAccounts.CreateAsync(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await ChangeAsync(await SignInAsync(other.Email), TestAccounts.Password, "a-valid-new-password-5")).StatusCode);
    }

    private async Task<string> SignInAsync(string email)
    {
        using var client = factory.CreateBrowserClient();
        using var response = await TestAccounts.LoginAsync(client, email, TestAccounts.Password);
        return TestAccounts.CookiePair(response, AuthCookieNames.AccessToken)!;
    }

    private async Task<HttpResponseMessage> ChangeAsync(string accessCookie, string current, string next)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/v1/me/password") { Content = JsonContent.Create(new ChangePasswordRequest(current, next)) };
        request.Headers.Add("Cookie", accessCookie);
        return await client.SendAsync(request);
    }
}
