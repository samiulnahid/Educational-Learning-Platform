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

/// <summary>Own container for the status-change tests.</summary>
public sealed class UserStatusApiFactory : AuthApiFactory;

/// <summary>
/// S1.5b: <c>POST /api/v1/users/{id}/status</c> against a disposable database: the transition rules, validation,
/// self and SuperAdmin protection, the atomic side effects of leaving Active (tokens of every purpose superseded,
/// every session and refresh-token family revoked, audit), reactivation restoring nothing, suspension end on the
/// injected clock, CSRF/Origin, authorization, response secrecy, and concurrency with sign-in, refresh, reset and
/// invitation acceptance (no server errors, consistent end state).
/// </summary>
public sealed class UserStatusTests(UserStatusApiFactory factory) : IClassFixture<UserStatusApiFactory>, IDisposable
{
    private const string NewPassword = "a-new-password-after-reset";
    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    public void Dispose() => factory.Clock.Reset();

    // ---- Leaving Active and coming back ----------------------------------------------------------------------

    [Fact]
    public async Task Block_ChangesTheStatus_SupersedesEveryToken_RevokesEverySession_AndAudits()
    {
        var start = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(start);
        var admin = await TestSessions.CreateAsync(factory);
        var account = await TestAccounts.CreateAsync(factory);
        var first = await SignInAsync(account.Email);
        var second = await SignInAsync(account.Email);
        var reset = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);
        await IssueAsync(account.Id, AccountTokenPurpose.Invitation);
        await IssueAsync(account.Id, AccountTokenPurpose.EmailVerification);
        var stamp = Stamp(account.Id);

        using var response = await ChangeAsync(admin, account.Id, "Blocked", "  Repeated abuse  ");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var json = await response.Content.ReadAsStringAsync();
        var body = JsonSerializer.Deserialize<UserDetailResponse>(json, InvitationTests.JsonOptions)!;
        Assert.Equal((account.Id, "Blocked", "Repeated abuse", start), (body.Id, body.Status, body.StatusReason, body.StatusChangedAt));
        AssertNoSecrets(json, account.Id);

        Assert.Equal(["Blocked", "Repeated abuse", start.ToString("O")], StatusRow(account.Id));
        Assert.Equal(stamp, Stamp(account.Id)); // the security stamp is not renewed
        Assert.Equal(["account_status_changed", "account_status_changed"], _db.Column($"SELECT revoked_reason FROM identity.sessions WHERE user_id = '{account.Id}' ORDER BY id"));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.refresh_tokens t JOIN identity.sessions s ON s.id = t.session_id WHERE s.user_id = '{account.Id}' AND t.consumed_at IS NULL"));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{account.Id}' AND consumed_at IS NULL"));

        var audit = _db.Rows($"SELECT outcome, actor_user_id, actor_role, changes->'status'->>'from', changes->'status'->>'to', changes->'statusReason'->>'to', metadata->>'revokedSessions', metadata->>'superseded' FROM audit.audit_logs WHERE action = 'identity.user_status_changed' AND entity_id = '{account.Id}'").Single();
        Assert.Equal(["Success", admin.UserId.ToString(), "SuperAdmin", "Active", "Blocked", "Repeated abuse", "2", "3"], audit);

        // Everything stops at once.
        Assert.Equal(HttpStatusCode.Unauthorized, (await MeAsync(first.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(second.Refresh)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await TestAccounts.LoginAsync(factory.CreateBrowserClient(), account.Email, TestAccounts.Password)).StatusCode);
        await AssertTokenInvalidAsync(await ResetAsync(reset));
    }

    [Fact]
    public async Task Reactivation_ClearsTheReason_AndRestoresNoSessionOrToken()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var account = await TestAccounts.CreateAsync(factory);
        var old = await SignInAsync(account.Email);
        var reset = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);
        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(admin, account.Id, "Suspended", "Check", until: DateTimeOffset.UtcNow.AddDays(1))).StatusCode);

        using var response = await ChangeAsync(admin, account.Id, "Active", "should be ignored");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<UserDetailResponse>(InvitationTests.JsonOptions))!;
        Assert.Equal(("Active", (string?)null, (DateTimeOffset?)null), (body.Status, body.StatusReason, body.SuspendedUntil));
        Assert.Equal(["Active", "", ""], _db.Rows($"SELECT status, coalesce(status_reason, ''), coalesce(suspended_until::text, '') FROM identity.users WHERE id = '{account.Id}'").Single());

        Assert.Equal(HttpStatusCode.Unauthorized, (await MeAsync(old.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(old.Refresh)).StatusCode);
        await AssertTokenInvalidAsync(await ResetAsync(reset));
        Assert.Equal(HttpStatusCode.OK, (await TestAccounts.LoginAsync(factory.CreateBrowserClient(), account.Email, TestAccounts.Password)).StatusCode);
        Assert.Equal(["Active", "Suspended", "Suspended", "Active"], _db.Column($"SELECT changes->'status'->>x FROM audit.audit_logs, (VALUES ('from'), ('to')) v(x) WHERE action = 'identity.user_status_changed' AND entity_id = '{account.Id}' ORDER BY occurred_at, id, x"));
    }

    [Fact]
    public async Task Suspension_WithAnEnd_DeniesSignInUntilTheEnd_ThenAllowsIt_WhileTheStatusStaysSuspended()
    {
        var start = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(start);
        var admin = await TestSessions.CreateAsync(factory);
        var account = await TestAccounts.CreateAsync(factory);

        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(admin, account.Id, "Suspended", "Cool-off", until: start.AddHours(1))).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await TestAccounts.LoginAsync(factory.CreateBrowserClient(), account.Email, TestAccounts.Password)).StatusCode);
        factory.Clock.FreezeAt(start.AddHours(1).AddSeconds(1));
        Assert.Equal(HttpStatusCode.OK, (await TestAccounts.LoginAsync(factory.CreateBrowserClient(), account.Email, TestAccounts.Password)).StatusCode);
        Assert.Equal("Suspended", _db.Single($"SELECT status FROM identity.users WHERE id = '{account.Id}'"));
    }

    [Fact]
    public async Task RepeatingTheSameStatus_UpdatesTheReason_AndIsAuditedAgain()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var account = await TestAccounts.CreateAsync(factory);
        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(admin, account.Id, "Disabled", "Left")).StatusCode);

        using var again = await ChangeAsync(admin, account.Id, "Disabled", "Left the school in October");

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal("Left the school in October", _db.Single($"SELECT status_reason FROM identity.users WHERE id = '{account.Id}'"));
        Assert.Equal(["Left", "Left the school in October"], _db.Column($"SELECT changes->'statusReason'->>'to' FROM audit.audit_logs WHERE action = 'identity.user_status_changed' AND entity_id = '{account.Id}' ORDER BY occurred_at, id"));
    }

    [Theory]
    [InlineData("Blocked", "Active")]
    [InlineData("Blocked", "Suspended")]
    [InlineData("Disabled", "Blocked")]
    [InlineData("Suspended", "Disabled")]
    [InlineData("Disabled", "Active")]
    public async Task AnyTransition_IsAllowed(string from, string to)
    {
        var admin = await TestSessions.CreateAsync(factory);
        var account = await TestAccounts.CreateAsync(factory);
        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(admin, account.Id, from, "First")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(admin, account.Id, to, to == "Active" ? null : "Second")).StatusCode);
        Assert.Equal(to, _db.Single($"SELECT status FROM identity.users WHERE id = '{account.Id}'"));
    }

    [Fact]
    public async Task APendingInvitation_IsInvalidatedByABlock_AndNotRevivedByReactivation()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var invitee = await TestAccounts.CreateAsync(factory, password: null, emailConfirmed: false);
        var invitation = await IssueAsync(invitee.Id, AccountTokenPurpose.Invitation);

        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(admin, invitee.Id, "Blocked", "Wrong person")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(admin, invitee.Id, "Active", null)).StatusCode);

        await AssertTokenInvalidAsync(await AcceptAsync(invitation));
        Assert.Equal("False", _db.Single($"SELECT password_hash IS NOT NULL FROM identity.users WHERE id = '{invitee.Id}'"));
    }

    // ---- Refusals change nothing -----------------------------------------------------------------------------

    [Theory]
    [InlineData("Suspended", null, null, "reason")]
    [InlineData("Blocked", "", null, "reason")]
    [InlineData("Disabled", "   ", null, "reason")]
    [InlineData("Suspended", "x", -60, "suspendedUntil")]
    [InlineData("Blocked", "x", 3600, "suspendedUntil")]
    [InlineData("Locked", "x", null, "status")]
    [InlineData("active", null, null, "status")]
    public async Task InvalidRequests_Are400_AndChangeNothing(string status, string? reason, int? endInSeconds, string field)
    {
        var admin = await TestSessions.CreateAsync(factory);
        var account = await TestAccounts.CreateAsync(factory);
        var session = await SignInAsync(account.Email);

        using var response = await ChangeAsync(admin, account.Id, status, reason, endInSeconds is { } s ? DateTimeOffset.UtcNow.AddSeconds(s) : null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("validation.failed", body.RootElement.GetProperty("code").GetString());
        Assert.True(body.RootElement.GetProperty("errors").TryGetProperty(field, out _), $"errors.{field}");
        AssertUnchanged(account.Id, session);
    }

    [Fact]
    public async Task ReasonLongerThan500Characters_Is400()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var account = await TestAccounts.CreateAsync(factory);

        using var response = await ChangeAsync(admin, account.Id, "Blocked", new string('r', 501));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(admin, account.Id, "Blocked", new string('r', 500))).StatusCode);
    }

    [Fact]
    public async Task OwnStatus_Is422_AndChangesNothing()
    {
        var admin = await TestSessions.CreateAsync(factory);

        using var response = await ChangeAsync(admin, admin.UserId, "Disabled", "Me");

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "identity.user.self_change_forbidden");
        Assert.Equal("Active", _db.Single($"SELECT status FROM identity.users WHERE id = '{admin.UserId}'"));
    }

    [Fact]
    public async Task AnotherSuperAdmin_IsProtected_AndConcurrentAttemptsOnEachOtherChangeNothing()
    {
        var first = await TestSessions.CreateAsync(factory);
        var second = await TestSessions.CreateAsync(factory);

        using var response = await ChangeAsync(first, second.UserId, "Blocked", "x");
        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "identity.user.superadmin_protected");

        var responses = await Task.WhenAll(
            Task.Run(() => ChangeAsync(first, second.UserId, "Disabled", "x")),
            Task.Run(() => ChangeAsync(second, first.UserId, "Disabled", "x")));
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode));
        Assert.Equal(["Active", "Active"], _db.Column($"SELECT status FROM identity.users WHERE id IN ('{first.UserId}', '{second.UserId}')"));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'identity.user_status_changed' AND entity_id IN ('{first.UserId}', '{second.UserId}')"));
    }

    [Fact]
    public async Task UnknownOrDeletedAccounts_Are404()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var deleted = await TestAccounts.CreateAsync(factory);
        _db.Execute($"UPDATE identity.users SET is_deleted = true WHERE id = '{deleted.Id}'");

        await AssertProblemAsync(await ChangeAsync(admin, Guid.NewGuid(), "Blocked", "x"), HttpStatusCode.NotFound, "identity.user.not_found");
        await AssertProblemAsync(await ChangeAsync(admin, deleted.Id, "Blocked", "x"), HttpStatusCode.NotFound, "identity.user.not_found");
        Assert.Equal("Active", _db.Single($"SELECT status FROM identity.users WHERE id = '{deleted.Id}'"));
    }

    [Fact]
    public async Task Anonymous_Is401()
    {
        var account = await TestAccounts.CreateAsync(factory);

        Assert.Equal(HttpStatusCode.Unauthorized, (await ChangeAsync(null, account.Id, "Blocked", "x")).StatusCode);
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData(SystemRoles.Student)]
    public async Task WithoutManageStatus_Is403_AndChangesNothing(string role)
    {
        var caller = await TestSessions.CreateAsync(factory, role);
        var account = await TestAccounts.CreateAsync(factory);
        var session = await SignInAsync(account.Email);

        Assert.Equal(HttpStatusCode.Forbidden, (await ChangeAsync(caller, account.Id, "Blocked", "x")).StatusCode);
        AssertUnchanged(account.Id, session);
    }

    [Fact]
    public async Task WithoutACsrfToken_Or_WithAForeignOrigin_Is403()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var account = await TestAccounts.CreateAsync(factory);
        var path = $"/api/v1/users/{account.Id}/status";
        using var client = factory.CreateClient(new() { BaseAddress = TestFrontend.BaseAddress });

        using (var noCsrf = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new ChangeUserStatusRequest("Blocked", "x", null)) })
        {
            noCsrf.Headers.Add("Origin", TestFrontend.Origin);
            noCsrf.Headers.Add("Cookie", admin.Cookie);
            await AssertProblemAsync(await client.SendAsync(noCsrf), HttpStatusCode.Forbidden, "auth.csrf_invalid");
        }

        var csrf = await TestFrontend.FetchCsrfAsync(client, admin.Cookie);
        using (var foreign = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new ChangeUserStatusRequest("Blocked", "x", null)) })
        {
            foreign.Headers.Add("Origin", "https://evil.example");
            foreign.Headers.Add("Cookie", $"{admin.Cookie}; {csrf.Cookie}");
            foreign.Headers.Add("X-CSRF-TOKEN", csrf.RequestToken);
            await AssertProblemAsync(await client.SendAsync(foreign), HttpStatusCode.Forbidden, "auth.origin_invalid");
        }

        Assert.Equal("Active", _db.Single($"SELECT status FROM identity.users WHERE id = '{account.Id}'"));
    }

    // ---- Concurrency ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Blocking_ConcurrentlyWithSignInRefreshResetAndAcceptance_NeverFails_AndEndsBlockedWithNothingUsable()
    {
        var admin = await TestSessions.CreateAsync(factory);
        for (var round = 0; round < 6; round++)
        {
            var account = await TestAccounts.CreateAsync(factory);
            var session = await SignInAsync(account.Email);
            var reset = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);
            var invitee = await TestAccounts.CreateAsync(factory, password: null, emailConfirmed: false);
            var invitation = await IssueAsync(invitee.Id, AccountTokenPurpose.Invitation);

            var responses = await Task.WhenAll(
                Task.Run(() => ChangeAsync(admin, account.Id, "Blocked", $"Round {round}")),
                Task.Run(() => ChangeAsync(admin, invitee.Id, "Blocked", $"Round {round}")),
                Task.Run(() => TestAccounts.LoginAsync(factory.CreateBrowserClient(), account.Email, TestAccounts.Password)),
                Task.Run(() => RefreshAsync(session.Refresh)),
                Task.Run(() => ResetAsync(reset)),
                Task.Run(() => AcceptAsync(invitation)));

            Assert.DoesNotContain(responses, r => (int)r.StatusCode >= 500);
            Assert.Equal(HttpStatusCode.OK, responses[0].StatusCode);
            Assert.Equal(HttpStatusCode.OK, responses[1].StatusCode);
            foreach (var id in new[] { account.Id, invitee.Id })
            {
                Assert.Equal("Blocked", _db.Single($"SELECT status FROM identity.users WHERE id = '{id}'"));
                Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.sessions WHERE user_id = '{id}' AND revoked_at IS NULL AND expires_at > now()"));
                Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{id}' AND consumed_at IS NULL"));
                Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.refresh_tokens t JOIN identity.sessions s ON s.id = t.session_id WHERE s.user_id = '{id}' AND t.consumed_at IS NULL"));
            }
        }
    }

    [Fact]
    public async Task ConcurrentStatusChanges_OnOneAccount_AllSucceed_AndTheAuditMatchesTheFinalState()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var account = await TestAccounts.CreateAsync(factory);
        string[] statuses = ["Blocked", "Disabled", "Suspended", "Active", "Blocked", "Disabled"];

        var responses = await Task.WhenAll(statuses.Select(status => Task.Run(() => ChangeAsync(admin, account.Id, status, status == "Active" ? null : "Concurrent"))));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var final = _db.Single($"SELECT status FROM identity.users WHERE id = '{account.Id}'");
        var lastAudited = _db.Single($"SELECT changes->'status'->>'to' FROM audit.audit_logs WHERE action = 'identity.user_status_changed' AND entity_id = '{account.Id}' ORDER BY occurred_at DESC, id DESC LIMIT 1");
        Assert.Equal(final, lastAudited);
        Assert.Equal("6", _db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'identity.user_status_changed' AND entity_id = '{account.Id}'"));

        // Each change saw the previous one: every audited "from" is the "to" of the change before it.
        var chain = _db.Rows($"SELECT changes->'status'->>'from', changes->'status'->>'to' FROM audit.audit_logs WHERE action = 'identity.user_status_changed' AND entity_id = '{account.Id}' ORDER BY occurred_at, id");
        for (var i = 1; i < chain.Count; i++)
        {
            Assert.Equal(chain[i - 1][1], chain[i][0]);
        }
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------

    private string Stamp(Guid userId) => _db.Single($"SELECT security_stamp FROM identity.users WHERE id = '{userId}'");

    private string[] StatusRow(Guid userId) =>
        _db.Rows($"SELECT status, status_reason, status_changed_at FROM identity.users WHERE id = '{userId}'").Single()
            .Select((value, i) => i == 2 ? DateTimeOffset.Parse(value, System.Globalization.CultureInfo.InvariantCulture).ToString("O") : value).ToArray();

    private void AssertUnchanged(Guid userId, (string Access, string Refresh) session)
    {
        Assert.Equal(["Active", ""], _db.Rows($"SELECT status, coalesce(status_reason, '') FROM identity.users WHERE id = '{userId}'").Single());
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.sessions WHERE user_id = '{userId}' AND revoked_at IS NOT NULL"));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'identity.user_status_changed' AND entity_id = '{userId}'"));
        Assert.NotNull(session.Access);
    }

    private void AssertNoSecrets(string json, Guid userId)
    {
        foreach (var name in new[] { "password", "hash", "stamp", "accessFailed", "concurrency", "normalized", "lockoutEnabled", "token" })
        {
            Assert.DoesNotContain(name, json, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain(Stamp(userId), json, StringComparison.Ordinal);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, body.RootElement.GetProperty("code").GetString());
    }

    private static async Task AssertTokenInvalidAsync(HttpResponseMessage response) =>
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "auth.token_invalid");

    private async Task<HttpResponseMessage> ChangeAsync(TestSessions.SignedIn? caller, Guid userId, string status, string? reason, DateTimeOffset? until = null)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/users/{userId}/status")
        {
            Content = JsonContent.Create(new ChangeUserStatusRequest(status, reason, until)),
        };
        request.Headers.Add("Accept-Language", "en");
        if (caller is not null)
        {
            request.Headers.Add("Cookie", caller.Cookie);
        }

        return await client.SendAsync(request);
    }

    private async Task<(string Access, string Refresh)> SignInAsync(string email)
    {
        using var client = factory.CreateBrowserClient();
        using var response = await TestAccounts.LoginAsync(client, email, TestAccounts.Password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (TestAccounts.CookiePair(response, AuthCookieNames.AccessToken)!, TestAccounts.CookiePair(response, AuthCookieNames.RefreshToken)!);
    }

    private async Task<HttpResponseMessage> MeAsync(string accessCookie)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Add("Cookie", accessCookie);
        return await client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> RefreshAsync(string refreshCookie)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/refresh");
        request.Headers.Add("Cookie", refreshCookie);
        return await client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> ResetAsync(string token)
    {
        using var client = factory.CreateBrowserClient();
        return await client.PostAsJsonAsync("/api/v1/auth/reset-password", new ResetPasswordRequest(token, NewPassword));
    }

    private async Task<HttpResponseMessage> AcceptAsync(string token)
    {
        using var client = factory.CreateBrowserClient();
        return await client.PostAsJsonAsync("/api/v1/auth/accept-invitation", new AcceptInvitationRequest(token, NewPassword));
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
