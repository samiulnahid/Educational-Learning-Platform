using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Application.Identity.Authentication.Login;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Own container for the multi-session lock-order tests.</summary>
public sealed class MultiSessionApiFactory : AuthApiFactory;

/// <summary>
/// S1.8: sign-in and logout can present two different sessions (the access cookie's and the refresh cookie's). Both
/// are now ended through <c>ISessionStore.RevokeManyAsync</c>, which locks them in PostgreSQL's uuid order, like
/// every other multi-session operation (revoke-others, password change, status change, administrator revocation).
/// Before, they were locked in arbitrary order and could deadlock with those operations.
/// <para>
/// The interleaving tests are deterministic: a raw transaction holds the lower session, the request is observed
/// waiting for a lock (<c>pg_stat_activity</c>), and only then does the raw transaction ask for the higher session.
/// With the fixed order the request holds nothing it needs; with any other order PostgreSQL reports a deadlock.
/// </para>
/// </summary>
public sealed class MultiSessionLockOrderTests(MultiSessionApiFactory factory) : IClassFixture<MultiSessionApiFactory>
{
    private const string NewPassword = "a-new-password-for-s18";
    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    // ---- Functional ----

    [Fact]
    public async Task SignIn_WithAccessAndRefreshCookiesOfDifferentSessions_EndsBoth_AndAuditsTheirIds()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var first = await SignInAsync(account.Email);
        var second = await SignInAsync(account.Email);

        using var response = await LoginAsync(account.Email, TestAccounts.Password, $"{first.Access}; {second.Refresh}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var replaced = ReplacedSessionIds(account.Id);
        Assert.Equal(new[] { first.SessionId, second.SessionId }.Order(), replaced.Order());
        foreach (var session in new[] { first, second })
        {
            Assert.Equal(LoginHandler.ReplacedReason, _db.Single($"SELECT revoked_reason FROM identity.sessions WHERE id = '{session.SessionId}'"));
            Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.refresh_tokens WHERE session_id = '{session.SessionId}' AND consumed_at IS NULL"));
        }

        // The new session works; the old cookies do not.
        var me = (await response.Content.ReadFromJsonAsync<MeResponse>())!;
        Assert.Equal("", _db.Single($"SELECT coalesce(revoked_reason, '') FROM identity.sessions WHERE id = '{me.Session.Id}'"));
    }

    [Fact]
    public async Task SignIn_AsAnotherAccount_EndsThePreviousAccountsSessions_AndRecordsOnlyIds()
    {
        var previous = await TestAccounts.CreateAsync(factory);
        var a = await SignInAsync(previous.Email);
        var b = await SignInAsync(previous.Email);
        var next = await TestAccounts.CreateAsync(factory);

        using var response = await LoginAsync(next.Email, TestAccounts.Password, $"{a.Access}; {b.Refresh}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new[] { a.SessionId, b.SessionId }.Order(), ReplacedSessionIds(next.Id).Order());
        Assert.Equal("2", _db.Single($"SELECT metadata->>'replacedSessions' FROM audit.audit_logs WHERE action = 'auth.sign_in' AND entity_id = '{next.Id}'"));
        // Ids only: no cookie or token value is ever stored in the audit.
        var metadata = _db.Single($"SELECT metadata::text FROM audit.audit_logs WHERE action = 'auth.sign_in' AND entity_id = '{next.Id}'");
        foreach (var cookie in new[] { a.Access, a.Refresh, b.Access, b.Refresh })
        {
            Assert.DoesNotContain(cookie.Split('=', 2)[1], metadata, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task SignIn_WithoutPresentedSessions_RecordsAnEmptyList()
    {
        var account = await TestAccounts.CreateAsync(factory);

        using var response = await LoginAsync(account.Email, TestAccounts.Password, null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(ReplacedSessionIds(account.Id));
    }

    [Fact]
    public async Task Logout_WithTwoSessionsOfTheSameUser_EndsBoth_AndAuditsEachOnce()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var first = await SignInAsync(account.Email);
        var second = await SignInAsync(account.Email);
        var untouched = await SignInAsync(account.Email);

        using var response = await LogoutAsync($"{first.Access}; {second.Refresh}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        foreach (var session in new[] { first, second })
        {
            Assert.Equal("logout", _db.Single($"SELECT revoked_reason FROM identity.sessions WHERE id = '{session.SessionId}'"));
            Assert.Equal("1", _db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'auth.sign_out' AND entity_id = '{account.Id}' AND metadata->>'sessionId' = '{session.SessionId}'"));
        }

        Assert.Equal("2", _db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'auth.sign_out' AND entity_id = '{account.Id}'"));
        Assert.Equal("", _db.Single($"SELECT coalesce(revoked_reason, '') FROM identity.sessions WHERE id = '{untouched.SessionId}'"));
    }

    // ---- Deterministic interleavings ----

    [Fact]
    public Task SignIn_TakesBothSessionLocksInUuidOrder_SoAHolderOfTheLowerOneCannotDeadlockIt() =>
        AssertNoDeadlockAsync(async (account, high, low) =>
            await LoginAsync(account.Email, TestAccounts.Password, $"{high.Access}; {low.Refresh}"), HttpStatusCode.OK);

    [Fact]
    public Task Logout_TakesBothSessionLocksInUuidOrder_SoAHolderOfTheLowerOneCannotDeadlockIt() =>
        AssertNoDeadlockAsync(async (_, high, low) => await LogoutAsync($"{high.Access}; {low.Refresh}"), HttpStatusCode.NoContent);

    /// <summary>
    /// The request is given the HIGHER session first (access cookie) and the lower one second (refresh cookie), the
    /// order the old code locked them in. A raw transaction holds the lower one; once the request waits for a lock,
    /// the raw transaction asks for the higher one. Ordered locking: the request holds nothing yet, both finish.
    /// Arbitrary order: the request holds the higher one, PostgreSQL detects the deadlock and aborts one of them.
    /// </summary>
    private async Task AssertNoDeadlockAsync(
        Func<TestAccounts.Account, SignedIn, SignedIn, Task<HttpResponseMessage>> request,
        HttpStatusCode expected)
    {
        var account = await TestAccounts.CreateAsync(factory);
        var one = await SignInAsync(account.Email);
        var two = await SignInAsync(account.Email);
        // PostgreSQL's uuid order decides which is lower (never .NET's Guid order).
        var ordered = _db.Column($"SELECT id FROM identity.sessions WHERE id IN ('{one.SessionId}', '{two.SessionId}') ORDER BY id");
        var (low, high) = ordered[0] == one.SessionId.ToString() ? (one, two) : (two, one);

        await using var holder = new NpgsqlConnection(factory.PostgresConnectionString);
        await holder.OpenAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await ExecuteAsync(holder, transaction, "SET LOCAL lock_timeout = '15s'");
        await ExecuteAsync(holder, transaction, $"SELECT id FROM identity.sessions WHERE id = '{low.SessionId}' FOR UPDATE");

        var pending = Task.Run(() => request(account, high, low));
        await WaitUntilAnotherSessionWaitsForALockAsync(factory.PostgresConnectionString, pending);

        // Fixed order: the request waits for `low` and holds no session lock, so this is granted at once.
        await ExecuteAsync(holder, transaction, $"SELECT id FROM identity.sessions WHERE id = '{high.SessionId}' FOR UPDATE");
        await transaction.CommitAsync();

        using var response = await pending;
        Assert.True(response.StatusCode == expected, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        foreach (var session in new[] { low, high })
        {
            Assert.NotEqual("", _db.Single($"SELECT coalesce(revoked_reason, '') FROM identity.sessions WHERE id = '{session.SessionId}'"));
        }
    }

    private static async Task WaitUntilAnotherSessionWaitsForALockAsync(string connectionString, Task request)
    {
        // A separate connection: the holder's own transaction must not run anything else meanwhile. (Not the holder's
        // ConnectionString: Npgsql drops the password from it once the connection is open.)
        await using var observer = new NpgsqlConnection(connectionString);
        await observer.OpenAsync();
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(20))
        {
            await using var command = new NpgsqlCommand(
                "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'",
                observer);
            if ((long)(await command.ExecuteScalarAsync())! > 0)
            {
                return;
            }

            if (request.IsCompleted)
            {
                throw new InvalidOperationException("The request finished without waiting for the held session lock.");
            }

            await Task.Delay(25);
        }

        throw new TimeoutException("The request never waited for the held session lock.");
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync();
    }

    // ---- Stress: two presented sessions racing every other multi-session operation ----

    public enum Racer
    {
        RevokeOthers,
        PasswordChange,
        StatusChange,
        AdminRevoke,
    }

    [Theory]
    [InlineData(Racer.RevokeOthers, false)]
    [InlineData(Racer.PasswordChange, false)]
    [InlineData(Racer.StatusChange, false)]
    [InlineData(Racer.AdminRevoke, false)]
    [InlineData(Racer.RevokeOthers, true)]
    [InlineData(Racer.PasswordChange, true)]
    [InlineData(Racer.StatusChange, true)]
    [InlineData(Racer.AdminRevoke, true)]
    public async Task TwoPresentedSessions_RacingAnotherMultiSessionOperation_NeverFail_AndBothEnd(Racer racer, bool logout)
    {
        var admin = await TestSessions.CreateAsync(factory);
        for (var round = 0; round < 8; round++)
        {
            var account = await TestAccounts.CreateAsync(factory);
            var first = await SignInAsync(account.Email);
            var second = await SignInAsync(account.Email);
            var third = await SignInAsync(account.Email);
            // Alternate which presented session is the higher one, so both orders are raced.
            var (byAccess, byRefresh) = round % 2 == 0 ? (first, second) : (second, first);

            var responses = await Task.WhenAll(
                Task.Run(() => logout
                    ? LogoutAsync($"{byAccess.Access}; {byRefresh.Refresh}")
                    : LoginAsync(account.Email, TestAccounts.Password, $"{byAccess.Access}; {byRefresh.Refresh}")),
                Task.Run(() => racer switch
                {
                    Racer.RevokeOthers => SendAsync(HttpMethod.Post, "/api/v1/me/sessions/revoke-others", third.Access),
                    Racer.PasswordChange => SendAsync(HttpMethod.Put, "/api/v1/me/password", third.Access,
                        JsonContent.Create(new ChangePasswordRequest(TestAccounts.Password, NewPassword))),
                    Racer.StatusChange => SendAsync(HttpMethod.Post, $"/api/v1/users/{account.Id}/status", admin.Cookie,
                        JsonContent.Create(new ChangeUserStatusRequest("Suspended", $"Round {round}", null))),
                    _ => SendAsync(HttpMethod.Post, $"/api/v1/users/{account.Id}/sessions/revoke", admin.Cookie),
                }));

            foreach (var response in responses)
            {
                Assert.True((int)response.StatusCode < 500, $"{racer}, round {round}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
                response.Dispose();
            }

            // Whoever won, neither presented session survives: the sign-in/logout ended them, or the other operation
            // (which ends the user's other sessions or all of them) did.
            Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.sessions WHERE id IN ('{first.SessionId}', '{second.SessionId}') AND revoked_at IS NULL"));
            Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.refresh_tokens WHERE session_id IN ('{first.SessionId}', '{second.SessionId}') AND consumed_at IS NULL"));
        }
    }

    // ---- Helpers ----

    private sealed record SignedIn(string Access, string Refresh, Guid SessionId);

    private List<Guid> ReplacedSessionIds(Guid userId)
    {
        var json = _db.Single($"SELECT metadata->'replacedSessionIds' FROM audit.audit_logs WHERE action = 'auth.sign_in' AND entity_id = '{userId}' ORDER BY occurred_at DESC, id DESC LIMIT 1");
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateArray().Select(e => e.GetGuid()).ToList();
    }

    private async Task<SignedIn> SignInAsync(string email)
    {
        using var response = await LoginAsync(email, TestAccounts.Password, null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = (await response.Content.ReadFromJsonAsync<MeResponse>())!;
        return new SignedIn(TestAccounts.CookiePair(response, AuthCookieNames.AccessToken)!, TestAccounts.CookiePair(response, AuthCookieNames.RefreshToken)!, me.Session.Id);
    }

    private async Task<HttpResponseMessage> LoginAsync(string email, string password, string? cookies)
    {
        using var client = factory.CreateBrowserClient();
        return await TestAccounts.LoginAsync(client, email, password, cookies);
    }

    private Task<HttpResponseMessage> LogoutAsync(string cookies) => SendAsync(HttpMethod.Post, "/api/v1/auth/logout", cookies);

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
}
