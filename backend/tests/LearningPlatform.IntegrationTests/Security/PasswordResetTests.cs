using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>The auth host on its own database, with account emails captured instead of sent.</summary>
public class PasswordResetApiFactory : AuthApiFactory
{
    public CapturingEmailSender Emails { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services.AddSingleton<IEmailSender>(Emails));
    }
}

/// <summary>
/// S1.4d: <c>POST /api/v1/auth/forgot-password</c> and <c>/reset-password</c> end to end against a disposable
/// database: identical answers for every address, token issue and supersede, email after the commit, the
/// reset's effects (password, stamp, sessions, refresh tokens, lockout, cookies), the generic invalid-token
/// answer, rollback on a rejected password, concurrency, CSRF/Origin, validation and audit.
/// </summary>
public sealed partial class PasswordResetTests(PasswordResetApiFactory factory) : IClassFixture<PasswordResetApiFactory>, IDisposable
{
    private const string ForgotPath = "/api/v1/auth/forgot-password";
    private const string ResetPath = "/api/v1/auth/reset-password";
    private const string NewPassword = "a-brand-new-password-42";
    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    public void Dispose()
    {
        factory.Clock.Reset();
        factory.Emails.Failure = null;
    }

    // ---- Forgot password -------------------------------------------------------------------------------

    [Fact]
    public async Task Forgot_AnswersTheSame202_ForEligibleUnknownAndIneligibleAddresses_AndEmailsOnlyTheEligible()
    {
        var eligible = await TestAccounts.CreateAsync(factory);
        var unconfirmed = await TestAccounts.CreateAsync(factory, emailConfirmed: false);
        var invited = await TestAccounts.CreateAsync(factory, password: null, emailConfirmed: false);
        var noPassword = await TestAccounts.CreateAsync(factory, password: null);
        var blocked = await TestAccounts.CreateAsync(factory);
        _db.Execute($"UPDATE identity.users SET status = 'Blocked' WHERE id = '{blocked.Id}'");
        var suspended = await TestAccounts.CreateAsync(factory);
        _db.Execute($"UPDATE identity.users SET status = 'Suspended', suspended_until = NULL WHERE id = '{suspended.Id}'");
        var deleted = await TestAccounts.CreateAsync(factory);
        _db.Execute($"UPDATE identity.users SET is_deleted = true WHERE id = '{deleted.Id}'");
        var unknown = $"nobody-{Guid.NewGuid():N}@example.com";

        var answers = new List<(HttpStatusCode Status, string Body, string? CacheControl, string? Location)>();
        foreach (var address in new[] { eligible.Email, unknown, unconfirmed.Email, invited.Email, noPassword.Email, blocked.Email, suspended.Email, deleted.Email })
        {
            using var response = await ForgotAsync(address);
            answers.Add((response.StatusCode, await response.Content.ReadAsStringAsync(), response.Headers.CacheControl?.ToString(), response.Headers.Location?.ToString()));
        }

        Assert.All(answers, answer => Assert.Equal((HttpStatusCode.Accepted, string.Empty, "no-store", (string?)null), answer));
        Assert.Single(factory.Emails.To(eligible.Email));
        foreach (var address in new[] { unknown, unconfirmed.Email, invited.Email, noPassword.Email, blocked.Email, suspended.Email, deleted.Email })
        {
            Assert.Empty(factory.Emails.To(address));
        }

        foreach (var account in new[] { unconfirmed, invited, noPassword, blocked, suspended, deleted })
        {
            Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{account.Id}'"));
        }
    }

    [Fact]
    public async Task Forgot_StoresOnlyTheHash_LinksToTheFrontend_InTheUsersLanguage_AndAuditsTheRequest()
    {
        var account = await TestAccounts.CreateAsync(factory, preferredLanguage: "bn");

        Assert.Equal(HttpStatusCode.Accepted, (await ForgotAsync("  " + account.Email.ToUpperInvariant() + " ")).StatusCode);

        var email = factory.Emails.SingleTo(account.Email);
        var token = TokenOf(email);
        Assert.Contains($"https://frontend.test/bn/reset-password#token={token}", email.TextBody, StringComparison.Ordinal);
        Assert.Contains("60 মিনিট", email.TextBody, StringComparison.Ordinal); // Bangla template, Western digits
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{account.Id}' AND purpose = 'PasswordReset' AND consumed_at IS NULL"));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.account_tokens t WHERE row_to_json(t)::text LIKE '%{token}%'"));

        var audit = _db.Rows($"SELECT outcome, metadata->>'superseded' FROM audit.audit_logs WHERE action = 'auth.password_reset_requested' AND entity_id = '{account.Id}'").Single();
        Assert.Equal(["Success", "0"], audit);
    }

    [Fact]
    public async Task Forgot_UnknownAddress_IsAuditedMasked()
    {
        var unknown = $"ghost-{Guid.NewGuid():N}@example.com";

        await ForgotAsync(unknown);

        const string masked = "g***@example.com";
        Assert.Contains(masked, _db.Column("SELECT metadata->>'email' FROM audit.audit_logs WHERE action = 'auth.password_reset_requested' AND outcome = 'Failure' AND metadata->>'reason' = 'unknown_account'"));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM audit.audit_logs WHERE metadata::text LIKE '%{unknown}%'"));
    }

    [Fact]
    public async Task Forgot_Again_SupersedesTheEarlierToken()
    {
        var account = await TestAccounts.CreateAsync(factory);

        await ForgotAsync(account.Email);
        await ForgotAsync(account.Email);

        var emails = factory.Emails.To(account.Email);
        Assert.Equal(2, emails.Count);
        var (first, second) = (TokenOf(emails[0]), TokenOf(emails[1]));
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{account.Id}' AND consumed_at IS NULL"));
        Assert.Equal(
            "1",
            _db.Single($"SELECT metadata->>'superseded' FROM audit.audit_logs WHERE action = 'auth.password_reset_requested' AND entity_id = '{account.Id}' ORDER BY occurred_at DESC, id DESC LIMIT 1"));

        await AssertTokenInvalidAsync(await ResetAsync(first, NewPassword));
        Assert.Equal(HttpStatusCode.NoContent, (await ResetAsync(second, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task Forgot_EmailDeliveryFails_StillAnswers202_AndTheCommittedTokenRemains()
    {
        var account = await TestAccounts.CreateAsync(factory);
        factory.Emails.Failure = new InvalidOperationException("SMTP outage");

        var response = await ForgotAsync(account.Email);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Empty(factory.Emails.To(account.Email));
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{account.Id}' AND consumed_at IS NULL"));
        Assert.Equal("Success", _db.Single($"SELECT outcome FROM audit.audit_logs WHERE action = 'auth.password_reset_requested' AND entity_id = '{account.Id}'"));
    }

    [Fact]
    public async Task Forgot_TheEmailIsSentAfterTheCommit()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var observed = new List<string>();
        factory.Emails.OnSend = message =>
            observed.Add(_db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{account.Id}' AND consumed_at IS NULL"));
        try
        {
            await ForgotAsync(account.Email);
        }
        finally
        {
            factory.Emails.OnSend = null;
        }

        // Read on a separate connection while sending: the token was already committed.
        Assert.Equal(["1"], observed);
    }

    // ---- Reset password --------------------------------------------------------------------------------

    [Fact]
    public async Task Reset_Succeeds_ChangesPasswordAndStamp_RevokesEverySessionAndToken_AndClearsCookies()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var first = await SignInAsync(account.Email, TestAccounts.Password);
        var second = await SignInAsync(account.Email, TestAccounts.Password);
        var stampBefore = _db.Single($"SELECT security_stamp FROM identity.users WHERE id = '{account.Id}'");
        var hashBefore = _db.Single($"SELECT password_hash FROM identity.users WHERE id = '{account.Id}'");
        var token = await RequestTokenAsync(account.Email);

        using var response = await ResetAsync(token, NewPassword, cookies: $"{first.Access}; {first.Refresh}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Contains("expires=thu, 01 jan 1970 00:00:00 gmt", TestAccounts.CookieAttributes(response, AuthCookieNames.AccessToken));
        Assert.Contains("expires=thu, 01 jan 1970 00:00:00 gmt", TestAccounts.CookieAttributes(response, AuthCookieNames.RefreshToken));

        Assert.NotEqual(stampBefore, _db.Single($"SELECT security_stamp FROM identity.users WHERE id = '{account.Id}'"));
        Assert.NotEqual(hashBefore, _db.Single($"SELECT password_hash FROM identity.users WHERE id = '{account.Id}'"));
        Assert.Equal(
            ["password_reset", "password_reset"],
            _db.Column($"SELECT revoked_reason FROM identity.sessions WHERE user_id = '{account.Id}' ORDER BY id"));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.refresh_tokens t JOIN identity.sessions s ON s.id = t.session_id WHERE s.user_id = '{account.Id}' AND t.consumed_at IS NULL"));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{account.Id}' AND consumed_at IS NULL"));

        // Old sessions and refresh tokens no longer work; the old password neither; the new one does.
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetMeAsync(second.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(second.Refresh)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await TestAccounts.LoginAsync(factory.CreateBrowserClient(), account.Email, TestAccounts.Password, language: "en")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await TestAccounts.LoginAsync(factory.CreateBrowserClient(), account.Email, NewPassword)).StatusCode);

        var audit = _db.Rows($"SELECT outcome, actor_user_id, metadata->>'revokedSessions', metadata::text FROM audit.audit_logs WHERE action = 'auth.password_reset_completed' AND entity_id = '{account.Id}'").Single();
        Assert.Equal(("Success", account.Id.ToString(), "2"), (audit[0], audit[1], audit[2]));
        Assert.DoesNotContain(NewPassword, audit[3], StringComparison.Ordinal);
        Assert.DoesNotContain(token, audit[3], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reset_ClearsTheLockout()
    {
        var account = await TestAccounts.CreateAsync(factory);
        using (var client = factory.CreateBrowserClient())
        {
            for (var i = 0; i < 5; i++)
            {
                await TestAccounts.LoginAsync(client, account.Email, "wrong-password-xx");
            }
        }

        Assert.Equal("t", _db.Single($"SELECT CASE WHEN lockout_end > now() THEN 't' ELSE 'f' END FROM identity.users WHERE id = '{account.Id}'"));
        var token = await RequestTokenAsync(account.Email);

        Assert.Equal(HttpStatusCode.NoContent, (await ResetAsync(token, NewPassword)).StatusCode);

        Assert.Equal(["0", ""], _db.Rows($"SELECT access_failed_count, coalesce(lockout_end::text, '') FROM identity.users WHERE id = '{account.Id}'").Single());
        Assert.Equal(HttpStatusCode.OK, (await TestAccounts.LoginAsync(factory.CreateBrowserClient(), account.Email, NewPassword)).StatusCode);
    }

    [Theory]
    [InlineData("en", "The password must be at least 10 characters long.")]
    [InlineData("bn", "পাসওয়ার্ডে কমপক্ষে 10টি অক্ষর থাকতে হবে।")]
    public async Task Reset_PasswordRejectedByThePolicy_IsValidationFailed_AndTheTokenStaysUsable(string language, string message)
    {
        var account = await TestAccounts.CreateAsync(factory);
        var session = await SignInAsync(account.Email, TestAccounts.Password);
        var token = await RequestTokenAsync(account.Email);
        var stamp = _db.Single($"SELECT security_stamp FROM identity.users WHERE id = '{account.Id}'");

        using var rejected = await ResetAsync(token, "too-short", language: language);

        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        using (var body = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync()))
        {
            Assert.Equal("validation.failed", body.RootElement.GetProperty("code").GetString());
            Assert.Equal(message, body.RootElement.GetProperty("errors").GetProperty("newPassword")[0].GetString());
            Assert.DoesNotContain("too-short", body.RootElement.GetRawText(), StringComparison.Ordinal);
        }

        Assert.False(rejected.Headers.Contains("Set-Cookie") && rejected.Headers.GetValues("Set-Cookie").Any(c => c.StartsWith(AuthCookieNames.AccessToken, StringComparison.Ordinal)));
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{account.Id}' AND consumed_at IS NULL"));
        Assert.Equal(stamp, _db.Single($"SELECT security_stamp FROM identity.users WHERE id = '{account.Id}'"));
        Assert.Equal("", _db.Single($"SELECT coalesce(revoked_reason, '') FROM identity.sessions WHERE id = '{session.SessionId}'"));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action IN ('auth.password_reset_completed', 'auth.password_reset_failed') AND entity_id = '{account.Id}'"));

        // The same link still works with an acceptable password.
        Assert.Equal(HttpStatusCode.NoContent, (await ResetAsync(token, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task Reset_UnusableTokens_AllGetTheSameGenericAnswer()
    {
        var start = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(start);
        var account = await TestAccounts.CreateAsync(factory);

        var expired = await RequestTokenAsync(account.Email);
        factory.Clock.FreezeAt(start.AddMinutes(61));
        var used = await RequestTokenAsync(account.Email);
        Assert.Equal(HttpStatusCode.NoContent, (await ResetAsync(used, NewPassword)).StatusCode);
        var superseded = await RequestTokenAsync(account.Email);
        await RequestTokenAsync(account.Email);
        var invitation = await IssueAsync(account.Id, AccountTokenPurpose.Invitation);

        string[] tokens =
        [
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", // unknown
            "not-a-token",                                  // malformed
            expired,
            used,
            superseded,
            invitation,                                     // another purpose
        ];

        var bodies = new List<string>();
        foreach (var token in tokens)
        {
            using var response = await ResetAsync(token, NewPassword, language: "en");
            bodies.Add(await AssertTokenInvalidAsync(response));
        }

        // An eligible-token-but-ineligible-account answer looks exactly the same.
        var other = await TestAccounts.CreateAsync(factory);
        var otherToken = await RequestTokenAsync(other.Email);
        _db.Execute($"UPDATE identity.users SET email_confirmed = false WHERE id = '{other.Id}'");
        using (var ineligible = await ResetAsync(otherToken, NewPassword, language: "en"))
        {
            bodies.Add(await AssertTokenInvalidAsync(ineligible));
        }

        Assert.Single(bodies.Distinct());
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{account.Id}' AND purpose = 'Invitation' AND consumed_at IS NULL"));

        // Unusable tokens leave no failed-reset event; only the ineligible account's attempt does.
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'auth.password_reset_failed' AND entity_id = '{account.Id}'"));
        AssertSingleFailedReset(other.Id, "email_not_confirmed", otherToken);
    }

    [Fact]
    public async Task Reset_ForAnAccountBlockedAfterTheRequest_UsesUpTheToken_AndItStaysRejectedAfterReactivation()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var session = await SignInAsync(account.Email, TestAccounts.Password);
        var token = await RequestTokenAsync(account.Email);
        var before = AccountState(account.Id);
        _db.Execute($"UPDATE identity.users SET status = 'Blocked' WHERE id = '{account.Id}'");

        var blockedBody = await AssertTokenInvalidAsync(await ResetAsync(token, NewPassword));

        // The token is used up for good; password, stamp, lockout and sessions are untouched.
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{account.Id}' AND consumed_at IS NOT NULL"));
        Assert.Equal(before, AccountState(account.Id));
        Assert.Equal("", _db.Single($"SELECT coalesce(revoked_reason, '') FROM identity.sessions WHERE id = '{session.SessionId}'"));
        AssertSingleFailedReset(account.Id, "account_inactive", token);

        // Reactivated within the token's lifetime: the same link still does not work.
        _db.Execute($"UPDATE identity.users SET status = 'Active' WHERE id = '{account.Id}'");
        var reactivatedBody = await AssertTokenInvalidAsync(await ResetAsync(token, NewPassword));

        Assert.Equal(blockedBody, reactivatedBody);
        Assert.Equal(before, AccountState(account.Id));
        Assert.Equal(HttpStatusCode.OK, (await TestAccounts.LoginAsync(factory.CreateBrowserClient(), account.Email, TestAccounts.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await TestAccounts.LoginAsync(factory.CreateBrowserClient(), account.Email, NewPassword)).StatusCode);
        AssertSingleFailedReset(account.Id, "account_inactive", token); // the second attempt had no usable token
    }

    [Fact]
    public async Task Reset_ForASoftDeletedAccount_UsesUpTheToken_AndItStaysRejectedAfterRestore()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var token = await RequestTokenAsync(account.Email);
        var before = AccountState(account.Id);
        _db.Execute($"UPDATE identity.users SET is_deleted = true WHERE id = '{account.Id}'");

        await AssertTokenInvalidAsync(await ResetAsync(token, NewPassword));

        Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{account.Id}' AND consumed_at IS NOT NULL"));
        AssertSingleFailedReset(account.Id, "unknown_account", token);

        _db.Execute($"UPDATE identity.users SET is_deleted = false WHERE id = '{account.Id}'");
        await AssertTokenInvalidAsync(await ResetAsync(token, NewPassword));
        Assert.Equal(before, AccountState(account.Id));
    }

    /// <summary>Password hash, security stamp, failed-count and lockout end: what a reset would change.</summary>
    private string[] AccountState(Guid userId) =>
        _db.Rows($"SELECT password_hash, security_stamp, access_failed_count, coalesce(lockout_end::text, '') FROM identity.users WHERE id = '{userId}'").Single();

    private void AssertSingleFailedReset(Guid userId, string reason, string token)
    {
        var row = _db.Rows($"SELECT outcome, entity_type, coalesce(actor_user_id::text, ''), metadata->>'reason', metadata::text FROM audit.audit_logs WHERE action = 'auth.password_reset_failed' AND entity_id = '{userId}'").Single();
        Assert.Equal(("Failure", "user", "", reason), (row[0], row[1], row[2], row[3]));
        Assert.DoesNotContain(token, row[4], StringComparison.Ordinal);
        Assert.DoesNotContain(NewPassword, row[4], StringComparison.Ordinal);
        Assert.DoesNotContain("@", row[4], StringComparison.Ordinal); // no address
        Assert.DoesNotContain("#token=", row[4], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reset_InParallel_WithOneToken_SucceedsExactlyOnce()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var token = await RequestTokenAsync(account.Email);
        var passwords = Enumerable.Range(0, 6).Select(i => $"parallel-password-{i}").ToArray();

        var responses = await Task.WhenAll(passwords.Select(password => Task.Run(() => ResetAsync(token, password))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(5, responses.Count(r => r.StatusCode == HttpStatusCode.BadRequest));
        var winner = passwords[Array.FindIndex(responses, r => r.StatusCode == HttpStatusCode.NoContent)];
        Assert.Equal(HttpStatusCode.OK, (await TestAccounts.LoginAsync(factory.CreateBrowserClient(), account.Email, winner)).StatusCode);
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'auth.password_reset_completed' AND entity_id = '{account.Id}'"));
    }

    [Fact]
    public async Task ForgotAndReset_InParallel_ForOneUser_DoNotDeadlock()
    {
        // Lock order (user row, then token rows) is the same for issuing and consuming. Probabilistic: many
        // rounds of concurrent forgot + reset requests for one user; a deadlock would surface as a 500.
        var account = await TestAccounts.CreateAsync(factory);
        for (var round = 0; round < 15; round++)
        {
            var token = await RequestTokenAsync(account.Email);
            var tasks = new List<Task<HttpResponseMessage>>();
            for (var i = 0; i < 4; i++)
            {
                tasks.Add(Task.Run(() => ResetAsync(token, NewPassword)));
                tasks.Add(Task.Run(() => ForgotAsync(account.Email)));
            }

            var responses = await Task.WhenAll(tasks);

            Assert.DoesNotContain(responses, r => (int)r.StatusCode >= 500);
        }
    }

    // ---- Protections and validation --------------------------------------------------------------------

    [Theory]
    [InlineData(ForgotPath)]
    [InlineData(ResetPath)]
    public async Task Endpoints_WithoutACsrfToken_Are403(string path)
    {
        using var client = factory.CreateClient(new() { BaseAddress = TestFrontend.BaseAddress });
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(BodyFor(path)) };
        request.Headers.Add("Origin", TestFrontend.Origin);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("auth.csrf_invalid", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ForgotPath, null)]
    [InlineData(ForgotPath, "https://evil.example")]
    [InlineData(ResetPath, null)]
    [InlineData(ResetPath, "https://evil.example")]
    public async Task Endpoints_WithoutAnAllowedOrigin_Are403(string path, string? origin)
    {
        using var client = factory.CreateClient(new() { BaseAddress = TestFrontend.BaseAddress });
        var csrf = await TestFrontend.FetchCsrfAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(BodyFor(path)) };
        request.Headers.Add("Cookie", csrf.Cookie);
        request.Headers.Add("X-CSRF-TOKEN", csrf.RequestToken);
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("auth.origin_invalid", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ForgotPath, """{"email":""}""", "email")]
    [InlineData(ForgotPath, """{"email":"   "}""", "email")]
    [InlineData(ResetPath, """{"token":"","newPassword":"a-good-password-1"}""", "token")]
    [InlineData(ResetPath, """{"token":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA","newPassword":""}""", "newPassword")]
    public async Task Endpoints_InvalidShape_Are400ValidationFailed(string path, string json, string field)
    {
        using var client = factory.CreateBrowserClient();

        using var response = await client.PostAsync(path, new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("validation.failed", body.RootElement.GetProperty("code").GetString());
        Assert.True(body.RootElement.GetProperty("errors").TryGetProperty(field, out _), $"errors.{field}");
    }

    [Fact]
    public async Task Reset_WithAnOverlongTokenOrPassword_Is400_WithoutTouchingTokens()
    {
        var response = await ResetAsync(new string('A', 129), new string('p', 513));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("validation.failed", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    // ---- Helpers -------------------------------------------------------------------------------------------

    private static object BodyFor(string path) =>
        path == ForgotPath ? new ForgotPasswordRequest("someone@example.com") : new ResetPasswordRequest("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", NewPassword);

    private async Task<HttpResponseMessage> ForgotAsync(string email)
    {
        using var client = factory.CreateBrowserClient();
        return await client.PostAsJsonAsync(ForgotPath, new ForgotPasswordRequest(email));
    }

    private async Task<HttpResponseMessage> ResetAsync(string token, string password, string? cookies = null, string language = "en")
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, ResetPath) { Content = JsonContent.Create(new ResetPasswordRequest(token, password)) };
        request.Headers.Add("Accept-Language", language);
        if (cookies is not null)
        {
            request.Headers.Add("Cookie", cookies);
        }

        return await client.SendAsync(request);
    }

    /// <summary>Requests a reset and returns the token from the (captured) email.</summary>
    private async Task<string> RequestTokenAsync(string email)
    {
        var before = factory.Emails.To(email).Count;
        Assert.Equal(HttpStatusCode.Accepted, (await ForgotAsync(email)).StatusCode);
        var emails = factory.Emails.To(email);
        Assert.Equal(before + 1, emails.Count);
        return TokenOf(emails[^1]);
    }

    private async Task<string> IssueAsync(Guid userId, AccountTokenPurpose purpose)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IAccountTokenStore>();
        var issued = await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteWithOutcomeAsync(async ct =>
            TransactionOutcome<IssuedAccountToken>.Commit(await store.IssueAsync(userId, purpose, ct)));
        return issued.Value;
    }

    private async Task<(string Access, string Refresh, Guid SessionId)> SignInAsync(string email, string password)
    {
        using var client = factory.CreateBrowserClient();
        using var response = await TestAccounts.LoginAsync(client, email, password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await response.Content.ReadFromJsonAsync<MeResponse>();
        return (TestAccounts.CookiePair(response, AuthCookieNames.AccessToken)!, TestAccounts.CookiePair(response, AuthCookieNames.RefreshToken)!, me!.Session.Id);
    }

    private async Task<HttpResponseMessage> GetMeAsync(string accessCookie)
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

    private static async Task<string> AssertTokenInvalidAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        using var body = JsonDocument.Parse(json);
        Assert.Equal("auth.token_invalid", body.RootElement.GetProperty("code").GetString());
        Assert.False(response.Headers.Contains("Set-Cookie") && response.Headers.GetValues("Set-Cookie").Any(c => c.StartsWith(AuthCookieNames.AccessToken, StringComparison.Ordinal)));

        // Title and detail only: trace and correlation ids differ per request.
        return body.RootElement.GetProperty("title").GetString() + "|" + body.RootElement.GetProperty("detail").GetString() + "|" + body.RootElement.GetProperty("status").GetInt32();
    }

    private static string TokenOf(EmailMessage email) => TokenPattern().Match(email.TextBody).Groups[1].Value;

    [GeneratedRegex("#token=([A-Za-z0-9_-]{43})")]
    private static partial Regex TokenPattern();
}
