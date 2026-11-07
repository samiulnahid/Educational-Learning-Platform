using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Own container for the admin session-revocation tests.</summary>
public sealed class AdminSessionRevokeApiFactory : AuthApiFactory;

/// <summary>
/// S1.6b: <c>POST /api/v1/users/{id}/sessions/revoke</c> against a disposable database: SuperAdmin with
/// <c>sessions.manage</c> only, the S1.5 target rules (404/422), every session and refresh token of the target dead at
/// once while its status, security stamp and account tokens stay, other users untouched, audit, CSRF/Origin, and
/// races with refresh, sign-in and a status change.
/// </summary>
public sealed class AdminSessionRevokeTests(AdminSessionRevokeApiFactory factory) : IClassFixture<AdminSessionRevokeApiFactory>
{
    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    [Fact]
    public async Task Revoke_EndsEveryTargetSession_LeavesStatusStampAndTokens_AndOtherUsersAlone()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var target = await TestAccounts.CreateAsync(factory);
        var first = await SignInAsync(target.Email);
        var second = await SignInAsync(target.Email);
        await IssueAsync(target.Id, AccountTokenPurpose.PasswordReset);
        await IssueAsync(target.Id, AccountTokenPurpose.Invitation);
        var stranger = await TestAccounts.CreateAsync(factory);
        var theirs = await SignInAsync(stranger.Email);
        var stamp = _db.Single($"SELECT security_stamp FROM identity.users WHERE id = '{target.Id}'");

        using var response = await RevokeAsync(admin, target.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var json = await response.Content.ReadAsStringAsync();
        using (var body = JsonDocument.Parse(json))
        {
            Assert.Equal(["revokedSessions"], body.RootElement.EnumerateObject().Select(p => p.Name));
            Assert.Equal(2, body.RootElement.GetProperty("revokedSessions").GetInt32());
        }

        Assert.Equal(["revoked_by_admin", "revoked_by_admin"], _db.Column($"SELECT revoked_reason FROM identity.sessions WHERE user_id = '{target.Id}' ORDER BY id"));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.refresh_tokens t JOIN identity.sessions s ON s.id = t.session_id WHERE s.user_id = '{target.Id}' AND t.consumed_at IS NULL"));
        foreach (var gone in new[] { first, second })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Get, "/api/v1/me", gone.Access)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(HttpMethod.Post, "/api/v1/auth/refresh", gone.Refresh)).StatusCode);
        }

        // Not touched: status, security stamp, outstanding account tokens; other users' sessions.
        Assert.Equal(["Active", stamp], _db.Rows($"SELECT status, security_stamp FROM identity.users WHERE id = '{target.Id}'").Single());
        Assert.Equal("2", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{target.Id}' AND consumed_at IS NULL"));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/api/v1/me", theirs.Access)).StatusCode);
        Assert.Equal("", _db.Single($"SELECT coalesce(revoked_reason, '') FROM identity.sessions WHERE id = '{theirs.SessionId}'"));

        // The user can sign in again.
        Assert.Equal(HttpStatusCode.OK, (await TestAccounts.LoginAsync(factory.CreateBrowserClient(), target.Email, TestAccounts.Password)).StatusCode);

        var audit = _db.Rows($"SELECT outcome, actor_user_id, actor_role, metadata->>'revokedSessions', metadata::text FROM audit.audit_logs WHERE action = 'identity.user_sessions_revoked' AND entity_id = '{target.Id}'").Single();
        Assert.Equal(["Success", admin.UserId.ToString(), "SuperAdmin", "2"], audit[..4]);
        foreach (var secret in new[] { "token", "hash", "cookie", "password", stamp, first.Access.Split('=')[1], first.Refresh.Split('=')[1] })
        {
            Assert.DoesNotContain(secret, audit[4] + json, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Revoke_WithNoActiveSession_Returns0_AndIsAudited()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var target = await TestAccounts.CreateAsync(factory);

        using var response = await RevokeAsync(admin, target.Id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, (await response.Content.ReadFromJsonAsync<RevokedSessionsResponse>(InvitationTests.JsonOptions))!.RevokedSessions);
        Assert.Equal("0", _db.Single($"SELECT metadata->>'revokedSessions' FROM audit.audit_logs WHERE action = 'identity.user_sessions_revoked' AND entity_id = '{target.Id}'"));
    }

    [Fact]
    public async Task Revoke_ABlockedOrPendingAccount_IsAllowed_AndKeepsItsStatus()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var pending = await TestAccounts.CreateAsync(factory, password: null, emailConfirmed: false);
        var blocked = await TestAccounts.CreateAsync(factory);
        _db.Execute($"UPDATE identity.users SET status = 'Blocked', status_reason = 'x' WHERE id = '{blocked.Id}'");

        Assert.Equal(HttpStatusCode.OK, (await RevokeAsync(admin, pending.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await RevokeAsync(admin, blocked.Id)).StatusCode);
        Assert.Equal("Blocked", _db.Single($"SELECT status FROM identity.users WHERE id = '{blocked.Id}'"));
    }

    // ---- Refusals ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Anonymous_Is401()
    {
        var target = await TestAccounts.CreateAsync(factory);

        Assert.Equal(HttpStatusCode.Unauthorized, (await RevokeAsync(null, target.Id)).StatusCode);
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData(SystemRoles.Student)]
    public async Task WithoutSessionsManage_Is403_AndChangesNothing(string role)
    {
        var caller = await TestSessions.CreateAsync(factory, role);
        var target = await TestAccounts.CreateAsync(factory);
        var session = await SignInAsync(target.Email);

        Assert.Equal(HttpStatusCode.Forbidden, (await RevokeAsync(caller, target.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/api/v1/me", session.Access)).StatusCode);
        AssertNotAudited(target.Id);
    }

    [Fact]
    public async Task OwnAccount_Is422_AndChangesNothing()
    {
        var admin = await TestSessions.CreateAsync(factory);

        await AssertProblemAsync(await RevokeAsync(admin, admin.UserId), HttpStatusCode.UnprocessableEntity, "identity.user.self_change_forbidden", "You cannot do this to your own account.");
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/api/v1/me", admin.Cookie)).StatusCode);
    }

    [Fact]
    public async Task AnotherSuperAdmin_Is422_AndChangesNothing()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var other = await TestSessions.CreateAsync(factory);

        await AssertProblemAsync(await RevokeAsync(admin, other.UserId), HttpStatusCode.UnprocessableEntity, "identity.user.superadmin_protected", null);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, "/api/v1/me", other.Cookie)).StatusCode);
        AssertNotAudited(other.UserId);
    }

    [Fact]
    public async Task UnknownOrDeleted_Is404_AndChangesNothing()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var deleted = await TestAccounts.CreateAsync(factory);
        var session = await SignInAsync(deleted.Email);
        _db.Execute($"UPDATE identity.users SET is_deleted = true WHERE id = '{deleted.Id}'");

        await AssertProblemAsync(await RevokeAsync(admin, Guid.NewGuid()), HttpStatusCode.NotFound, "identity.user.not_found", null);
        await AssertProblemAsync(await RevokeAsync(admin, deleted.Id), HttpStatusCode.NotFound, "identity.user.not_found", null);
        Assert.Equal("", _db.Single($"SELECT coalesce(revoked_reason, '') FROM identity.sessions WHERE id = '{session.SessionId}'"));
        AssertNotAudited(deleted.Id);
    }

    [Fact]
    public async Task WithoutCsrf_OrWithAForeignOrigin_Is403()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var target = await TestAccounts.CreateAsync(factory);
        await SignInAsync(target.Email);
        var path = $"/api/v1/users/{target.Id}/sessions/revoke";
        using var client = factory.CreateClient(new() { BaseAddress = TestFrontend.BaseAddress });

        using (var noCsrf = new HttpRequestMessage(HttpMethod.Post, path))
        {
            noCsrf.Headers.Add("Origin", TestFrontend.Origin);
            noCsrf.Headers.Add("Cookie", admin.Cookie);
            await AssertProblemAsync(await client.SendAsync(noCsrf), HttpStatusCode.Forbidden, "auth.csrf_invalid", null);
        }

        var csrf = await TestFrontend.FetchCsrfAsync(client, admin.Cookie);
        using (var foreign = new HttpRequestMessage(HttpMethod.Post, path))
        {
            foreign.Headers.Add("Origin", "https://evil.example");
            foreign.Headers.Add("Cookie", $"{admin.Cookie}; {csrf.Cookie}");
            foreign.Headers.Add("X-CSRF-TOKEN", csrf.RequestToken);
            await AssertProblemAsync(await client.SendAsync(foreign), HttpStatusCode.Forbidden, "auth.origin_invalid", null);
        }

        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.sessions WHERE user_id = '{target.Id}' AND revoked_at IS NOT NULL"));
    }

    // ---- Concurrency ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Revoke_RacingRefreshSignInAndAStatusChange_NeverFails_AndLeavesNoLiveSession()
    {
        var admin = await TestSessions.CreateAsync(factory);
        for (var round = 0; round < 6; round++)
        {
            var target = await TestAccounts.CreateAsync(factory);
            var first = await SignInAsync(target.Email);
            var second = await SignInAsync(target.Email);

            var responses = await Task.WhenAll(
                Task.Run(() => RevokeAsync(admin, target.Id)),
                Task.Run(() => SendAsync(HttpMethod.Post, "/api/v1/auth/refresh", first.Refresh)),
                Task.Run(() => SendAsync(HttpMethod.Post, "/api/v1/auth/refresh", second.Refresh)),
                Task.Run(() => TestAccounts.LoginAsync(factory.CreateBrowserClient(), target.Email, TestAccounts.Password)),
                Task.Run(() => ChangeStatusAsync(admin, target.Id, "Suspended", $"Round {round}")));

            Assert.DoesNotContain(responses, r => (int)r.StatusCode >= 500);
            Assert.Equal(HttpStatusCode.OK, responses[0].StatusCode);
            Assert.Equal(HttpStatusCode.OK, responses[4].StatusCode);

            // Whatever the order: the sessions that existed are revoked, a sign-in before the suspension was revoked
            // by it and one after it was refused, so nothing is left alive and no refresh token is usable.
            Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.sessions WHERE user_id = '{target.Id}' AND revoked_at IS NULL AND expires_at > now()"));
            Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.refresh_tokens t JOIN identity.sessions s ON s.id = t.session_id WHERE s.user_id = '{target.Id}' AND t.consumed_at IS NULL"));
            Assert.Equal("Suspended", _db.Single($"SELECT status FROM identity.users WHERE id = '{target.Id}'"));
            Assert.Equal("1", _db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'identity.user_sessions_revoked' AND entity_id = '{target.Id}'"));
        }
    }

    [Fact]
    public async Task Revoke_RacingASecondRevokeAndRefreshes_RevokesEachSessionOnce()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var target = await TestAccounts.CreateAsync(factory);
        var sessions = new List<SignedIn>();
        for (var i = 0; i < 3; i++)
        {
            sessions.Add(await SignInAsync(target.Email));
        }

        var responses = await Task.WhenAll(
            new[] { Task.Run(() => RevokeAsync(admin, target.Id)), Task.Run(() => RevokeAsync(admin, target.Id)) }
                .Concat(sessions.Select(s => Task.Run(() => SendAsync(HttpMethod.Post, "/api/v1/auth/refresh", s.Refresh)))));

        Assert.DoesNotContain(responses, r => (int)r.StatusCode >= 500);
        var counts = new List<int>();
        foreach (var response in responses.Take(2))
        {
            counts.Add((await response.Content.ReadFromJsonAsync<RevokedSessionsResponse>(InvitationTests.JsonOptions))!.RevokedSessions);
        }

        Assert.Equal(3, counts.Sum()); // each session revoked exactly once
        Assert.Equal("3", _db.Single($"SELECT count(*) FROM identity.sessions WHERE user_id = '{target.Id}' AND revoked_reason = 'revoked_by_admin'"));
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------

    private sealed record SignedIn(string Access, string Refresh, Guid SessionId);

    private void AssertNotAudited(Guid userId) =>
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'identity.user_sessions_revoked' AND entity_id = '{userId}'"));

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code, string? detail)
    {
        Assert.Equal(status, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, body.RootElement.GetProperty("code").GetString());
        if (detail is not null)
        {
            Assert.Equal(detail, body.RootElement.GetProperty("detail").GetString());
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

    private Task<HttpResponseMessage> RevokeAsync(TestSessions.SignedIn? caller, Guid userId) =>
        SendAsync(HttpMethod.Post, $"/api/v1/users/{userId}/sessions/revoke", caller?.Cookie);

    private async Task<HttpResponseMessage> ChangeStatusAsync(TestSessions.SignedIn caller, Guid userId, string status, string reason)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/users/{userId}/status") { Content = JsonContent.Create(new ChangeUserStatusRequest(status, reason, null)) };
        request.Headers.Add("Cookie", caller.Cookie);
        return await client.SendAsync(request);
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

    private async Task IssueAsync(Guid userId, AccountTokenPurpose purpose)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IAccountTokenStore>();
        await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteWithOutcomeAsync(async ct =>
            TransactionOutcome<IssuedAccountToken>.Commit(await store.IssueAsync(userId, purpose, ct)));
    }
}
