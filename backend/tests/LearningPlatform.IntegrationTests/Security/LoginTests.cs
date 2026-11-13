using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Counts password-hash verifications, to prove every failure path does the same work.</summary>
public sealed class CountingPasswordHasher(IOptions<PasswordHasherOptions> options, LoginApiFactory factory) : IPasswordHasher<ApplicationUser>
{
    private readonly PasswordHasher<ApplicationUser> _inner = new(options);

    public string HashPassword(ApplicationUser user, string password) => _inner.HashPassword(user, password);

    public PasswordVerificationResult VerifyHashedPassword(ApplicationUser user, string hashedPassword, string providedPassword)
    {
        Interlocked.Increment(ref factory.Verifications);
        return _inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
    }
}

/// <summary>Disposable database, adjustable clock, probe endpoints and a counting password hasher.</summary>
public class LoginApiFactory : AuthApiFactory
{
    public int Verifications;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
            services.AddScoped<IPasswordHasher<ApplicationUser>>(sp =>
                new CountingPasswordHasher(sp.GetRequiredService<IOptions<PasswordHasherOptions>>(), this)));
    }
}

/// <summary>
/// S1.3d: <c>POST /api/v1/auth/login</c> against a disposable PostgreSQL database: cookies, the safe
/// response, sessions and refresh tokens, identical failures, lockout, concurrency, re-hashing and audit.
/// </summary>
public sealed class LoginTests(LoginApiFactory factory) : IClassFixture<LoginApiFactory>
{
    private const string MePath = "/api/v1/test-auth/me";

    [Fact]
    public async Task Success_SetsHardenedCookies_ReturnsTheSafeResponse_AndCreatesTheSession()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.AcademicAdmin, preferredLanguage: "en");
        using var client = factory.CreateBrowserClient();

        var response = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
        var body = await response.Content.ReadAsStringAsync();
        var me = JsonSerializer.Deserialize<MeResponse>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal((account.Id, account.Email, "Login Test", SystemRoles.AcademicAdmin), (me.Id, me.Email, me.FullName, me.Role));
        Assert.Empty(me.Permissions);
        Assert.Equal(("en", "en"), (me.PreferredLanguage, me.EffectiveLanguage));
        Assert.InRange(me.Session.AccessTokenExpiresAt - factory.Clock.GetUtcNow(), TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15));

        var accessCookie = TestAccounts.CookiePair(response, AuthCookieNames.AccessToken)!;
        var refreshCookie = TestAccounts.CookiePair(response, AuthCookieNames.RefreshToken)!;
        Assert.Equal(["httponly", "max-age=900", "path=/", "samesite=lax", "secure"], TestAccounts.CookieAttributes(response, AuthCookieNames.AccessToken).Order());
        Assert.Equal(["httponly", "max-age=1209600", "path=/api/v1/auth", "samesite=strict", "secure"], TestAccounts.CookieAttributes(response, AuthCookieNames.RefreshToken).Order());
        Assert.DoesNotContain(accessCookie.Split('=', 2)[1], body, StringComparison.Ordinal);
        Assert.DoesNotContain(refreshCookie.Split('=', 2)[1], body, StringComparison.Ordinal);
        foreach (var forbidden in new[] { "password", "stamp", "token\"", "hash" })
        {
            Assert.DoesNotContain(forbidden, body, StringComparison.OrdinalIgnoreCase);
        }

        // The session, its stamp hash and the refresh token (stored only as SHA-256 of the cookie value).
        var stamp = Single($"SELECT security_stamp FROM identity.users WHERE id = '{account.Id}'");
        Assert.Equal(
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(stamp))),
            Single($"SELECT encode(security_stamp_hash, 'hex') FROM identity.sessions WHERE id = '{me.Session.Id}' AND user_id = '{account.Id}' AND revoked_at IS NULL"));
        var refreshHash = Convert.ToHexStringLower(SHA256.HashData(Convert.FromBase64String(Base64UrlToBase64(refreshCookie.Split('=', 2)[1]))));
        Assert.Equal("1", Single($"SELECT count(*) FROM identity.refresh_tokens WHERE session_id = '{me.Session.Id}' AND encode(token_hash, 'hex') = '{refreshHash}' AND consumed_at IS NULL AND expires_at = (SELECT expires_at FROM identity.sessions WHERE id = '{me.Session.Id}')"));
        Assert.Equal("0", Single($"SELECT access_failed_count FROM identity.users WHERE id = '{account.Id}'"));
        Assert.Equal("t", Single($"SELECT (last_login_at IS NOT NULL)::text::char FROM identity.users WHERE id = '{account.Id}'"));

        // The access token works for the new session.
        Assert.Equal(HttpStatusCode.OK, (await GetWithCookieAsync(MePath, accessCookie)).StatusCode);

        // Audit: one success event referencing the user and the session.
        var audit = Rows($"SELECT action, outcome, entity_id, metadata::text FROM audit.audit_logs WHERE entity_id = '{account.Id}' ORDER BY id");
        var signIn = Assert.Single(audit);
        Assert.Equal(("auth.sign_in", "Success"), (signIn[0], signIn[1]));
        Assert.Contains(me.Session.Id.ToString(), signIn[3], StringComparison.Ordinal);
    }

    [Fact]
    public async Task SuperAdmin_ReceivesEveryPermission_AndTheDefaultLanguageWhenNoneIsSet()
    {
        // S2.5: the password alone gives a challenge; the /me answer comes after the second factor.
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrolled = await TestTwoFactor.EnrollAsync(factory, account.Id);
        using var client = factory.CreateBrowserClient();

        var me = await (await TestTwoFactor.SignInAsync(client, factory, account.Email, enrolled.Secret)).Content.ReadFromJsonAsync<MeResponse>();

        Assert.Equal(Permissions.All, me!.Permissions);
        Assert.Null(me.PreferredLanguage);
        Assert.Equal("bn", me.EffectiveLanguage); // platform default in the test database
    }

    public static TheoryData<string> FailureCases =>
    [
        "unknown email", "wrong password", "locked", "suspended", "suspended until later", "blocked", "disabled",
        "deleted", "unconfirmed email", "no password",
    ];

    /// <summary>Every failure: same status, code, title and detail, no cookies, one hash verification, one audit event.</summary>
    [Theory]
    [MemberData(nameof(FailureCases))]
    public async Task EveryFailure_LooksIdentical_DoesTheSameWork_AndIsAudited(string scenario)
    {
        var (email, password, userId, reason) = await ArrangeFailureAsync(scenario);
        using var client = factory.CreateBrowserClient();
        Interlocked.Exchange(ref factory.Verifications, 0);

        var response = await TestAccounts.LoginAsync(client, email, password, language: "en");

        Assert.Equal(1, Volatile.Read(ref factory.Verifications));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(TestAccounts.CookiePair(response, AuthCookieNames.AccessToken));
        Assert.Null(TestAccounts.CookiePair(response, AuthCookieNames.RefreshToken));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        Assert.Equal(
            ("auth.invalid_credentials", "Sign-in failed", "The email address or password is incorrect."),
            (root.GetProperty("code").GetString(), root.GetProperty("title").GetString(), root.GetProperty("detail").GetString()));
        Assert.Equal(
            ["code", "correlationId", "detail", "instance", "status", "title", "traceId", "type"],
            root.EnumerateObject().Select(p => p.Name).Order());

        var events = userId is null
            ? Rows($"SELECT action, entity_id, metadata->>'reason', metadata->>'email', metadata::text FROM audit.audit_logs WHERE metadata->>'email' = '{EmailMaskOf(email)}' ORDER BY id")
            : Rows($"SELECT action, entity_id, metadata->>'reason', metadata->>'email', metadata::text FROM audit.audit_logs WHERE entity_id = '{userId}' ORDER BY id");
        var failed = Assert.Single(events);
        Assert.Equal(("auth.sign_in_failed", reason), (failed[0], failed[2]));
        Assert.Equal(userId?.ToString() ?? "<null>", failed[1]);
        Assert.Equal(userId is null ? EmailMaskOf(email) : "<null>", failed[3]); // D-7
        Assert.DoesNotContain(password, failed[4], StringComparison.Ordinal);
        Assert.DoesNotContain(email, failed[4], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Failure_IsLocalized_AndKeepsItsCode()
    {
        using var client = factory.CreateBrowserClient();

        var response = await TestAccounts.LoginAsync(client, $"nobody-{Guid.NewGuid():N}@example.com", "whatever-password", language: "bn");

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("auth.invalid_credentials", body.RootElement.GetProperty("code").GetString());
        Assert.Equal("সাইন ইন ব্যর্থ হয়েছে", body.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task FiveFailures_LockTheAccount_UntilFifteenMinutesPass()
    {
        var account = await TestAccounts.CreateAsync(factory);
        using var client = factory.CreateBrowserClient();
        try
        {
            for (var attempt = 1; attempt <= 5; attempt++)
            {
                Assert.Equal(HttpStatusCode.Unauthorized, (await TestAccounts.LoginAsync(client, account.Email, "wrong-password-" + attempt)).StatusCode);
            }

            var lockoutEnd = DateTimeOffset.Parse(Single($"SELECT lockout_end FROM identity.users WHERE id = '{account.Id}'"), System.Globalization.CultureInfo.InvariantCulture);
            Assert.InRange(lockoutEnd - factory.Clock.GetUtcNow(), TimeSpan.FromMinutes(14.9), TimeSpan.FromMinutes(15));
            Assert.Equal(["auth.lockout"], Column($"SELECT action FROM audit.audit_logs WHERE entity_id = '{account.Id}' AND action = 'auth.lockout'"));

            // The correct password is refused while locked, and that attempt does not extend the lockout.
            Assert.Equal(HttpStatusCode.Unauthorized, (await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password)).StatusCode);
            Assert.Equal("locked_out", Column($"SELECT metadata->>'reason' FROM audit.audit_logs WHERE entity_id = '{account.Id}' ORDER BY id").Last());

            factory.Clock.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(1));

            Assert.Equal(HttpStatusCode.OK, (await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password)).StatusCode);
            Assert.Equal("0", Single($"SELECT access_failed_count FROM identity.users WHERE id = '{account.Id}'"));
        }
        finally
        {
            factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task SuccessfulSignIn_ResetsTheFailureCount()
    {
        var account = await TestAccounts.CreateAsync(factory);
        using var client = factory.CreateBrowserClient();

        for (var i = 0; i < 4; i++)
        {
            await TestAccounts.LoginAsync(client, account.Email, "wrong-password");
        }

        Assert.Equal("4", Single($"SELECT access_failed_count FROM identity.users WHERE id = '{account.Id}'"));
        Assert.Equal(HttpStatusCode.OK, (await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password)).StatusCode);
        Assert.Equal("0", Single($"SELECT access_failed_count FROM identity.users WHERE id = '{account.Id}'"));

        for (var i = 0; i < 4; i++)
        {
            await TestAccounts.LoginAsync(client, account.Email, "wrong-password");
        }

        Assert.Equal(HttpStatusCode.OK, (await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password)).StatusCode);
    }

    [Fact]
    public async Task ConcurrentFailures_AreSerialized_AndCannotBypassTheLockout()
    {
        var account = await TestAccounts.CreateAsync(factory);

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(async () =>
        {
            using var client = factory.CreateBrowserClient();
            return (await TestAccounts.LoginAsync(client, account.Email, "parallel-wrong-" + i)).StatusCode;
        })));

        Assert.All(responses, status => Assert.Equal(HttpStatusCode.Unauthorized, status));
        var reasons = Column($"SELECT metadata->>'reason' FROM audit.audit_logs WHERE entity_id = '{account.Id}' AND action = 'auth.sign_in_failed'");
        Assert.Equal(5, reasons.Count(r => r == "invalid_password"));
        Assert.Equal(3, reasons.Count(r => r == "locked_out"));
        Assert.Single(Column($"SELECT 1 FROM audit.audit_logs WHERE entity_id = '{account.Id}' AND action = 'auth.lockout'"));

        using var after = factory.CreateBrowserClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await TestAccounts.LoginAsync(after, account.Email, TestAccounts.Password)).StatusCode);
    }

    [Fact]
    public async Task ConcurrentSuccesses_EachGetTheirOwnSession()
    {
        var account = await TestAccounts.CreateAsync(factory);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
        {
            using var client = factory.CreateBrowserClient();
            return (await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password)).StatusCode;
        })));

        Assert.All(responses, status => Assert.Equal(HttpStatusCode.OK, status));
        Assert.Equal("4", Single($"SELECT count(*) FROM identity.sessions WHERE user_id = '{account.Id}' AND revoked_at IS NULL"));
    }

    [Fact]
    public async Task OutdatedPasswordHash_IsUpgraded_AndTheNewSessionUsesTheNewStamp()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var oldSession = await TestSessions.AddSessionAsync(factory, account.Id, SystemRoles.AcademicAdmin);
        var legacyHasher = new PasswordHasher<ApplicationUser>(Options.Create(new PasswordHasherOptions { CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV2 }));
        var legacyHash = legacyHasher.HashPassword(null!, TestAccounts.Password);
        await ExecuteAsync($"UPDATE identity.users SET password_hash = '{legacyHash}' WHERE id = '{account.Id}'");
        var stampBefore = Single($"SELECT security_stamp FROM identity.users WHERE id = '{account.Id}'");
        using var client = factory.CreateBrowserClient();

        var response = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var newHash = Single($"SELECT password_hash FROM identity.users WHERE id = '{account.Id}'");
        Assert.NotEqual(legacyHash, newHash);
        Assert.Equal(0x01, Convert.FromBase64String(newHash)[0]); // Identity V3 format
        var stampAfter = Single($"SELECT security_stamp FROM identity.users WHERE id = '{account.Id}'");
        Assert.NotEqual(stampBefore, stampAfter); // re-hashing renewed the security stamp

        var me = await response.Content.ReadFromJsonAsync<MeResponse>();
        Assert.Equal(
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(stampAfter))),
            Single($"SELECT encode(security_stamp_hash, 'hex') FROM identity.sessions WHERE id = '{me!.Session.Id}'"));
        Assert.Equal(HttpStatusCode.OK, (await GetWithCookieAsync(MePath, TestAccounts.CookiePair(response, AuthCookieNames.AccessToken)!)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetWithCookieAsync(MePath, oldSession.Cookie)).StatusCode);
    }

    /// <summary>Re-hash and failure-count reset are two Identity updates in one unit of work.</summary>
    [Fact]
    public async Task OutdatedPasswordHash_AfterEarlierFailures_SignsInAndResetsTheCount()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var legacyHasher = new PasswordHasher<ApplicationUser>(Options.Create(new PasswordHasherOptions { CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV2 }));
        await ExecuteAsync($"UPDATE identity.users SET password_hash = '{legacyHasher.HashPassword(null!, TestAccounts.Password)}', access_failed_count = 2 WHERE id = '{account.Id}'");
        using var client = factory.CreateBrowserClient();

        var response = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("0", Single($"SELECT access_failed_count FROM identity.users WHERE id = '{account.Id}'"));
        Assert.Equal(0x01, Convert.FromBase64String(Single($"SELECT password_hash FROM identity.users WHERE id = '{account.Id}'"))[0]);
    }

    [Fact]
    public async Task SigningInAgain_RevokesThePresentedSession()
    {
        var account = await TestAccounts.CreateAsync(factory);
        using var client = factory.CreateBrowserClient();
        var first = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);
        var firstSession = (await first.Content.ReadFromJsonAsync<MeResponse>())!.Session.Id;
        var firstAccess = TestAccounts.CookiePair(first, AuthCookieNames.AccessToken)!;
        var firstRefresh = TestAccounts.CookiePair(first, AuthCookieNames.RefreshToken)!;

        var second = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password, $"{firstAccess}; {firstRefresh}");

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(LearningPlatform.Application.Identity.Authentication.Login.LoginHandler.ReplacedReason, Single($"SELECT revoked_reason FROM identity.sessions WHERE id = '{firstSession}'"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetWithCookieAsync(MePath, firstAccess)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetWithCookieAsync(MePath, TestAccounts.CookiePair(second, AuthCookieNames.AccessToken)!)).StatusCode);
    }

    [Fact]
    public async Task Login_RequiresOriginAndCsrfToken()
    {
        var account = await TestAccounts.CreateAsync(factory);
        using var raw = factory.CreateDefaultClient(TestFrontend.BaseAddress);

        using var noToken = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new LoginRequest(account.Email, TestAccounts.Password)) };
        noToken.Headers.Add("Origin", TestFrontend.Origin);
        using var foreignOrigin = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new LoginRequest(account.Email, TestAccounts.Password)) };
        foreignOrigin.Headers.Add("Origin", "https://evil.test");

        Assert.Equal("auth.csrf_invalid", await CodeAsync(await raw.SendAsync(noToken)));
        Assert.Equal("auth.origin_invalid", await CodeAsync(await raw.SendAsync(foreignOrigin)));
        Assert.Empty(Column($"SELECT 1 FROM audit.audit_logs WHERE entity_id = '{account.Id}'"));
    }

    [Theory]
    [InlineData("", TestAccounts.Password)]
    [InlineData("someone@example.com", "")]
    public async Task MissingFields_Return400_WithoutTouchingAnyAccount(string email, string password)
    {
        using var client = factory.CreateBrowserClient();

        var response = await TestAccounts.LoginAsync(client, email, password);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await CodeAsync(response));
    }

    [Fact]
    public async Task OverlongPassword_IsRejectedBeforeHashing()
    {
        using var client = factory.CreateBrowserClient();
        Interlocked.Exchange(ref factory.Verifications, 0);

        var response = await TestAccounts.LoginAsync(client, "someone@example.com", new string('p', 513));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, Volatile.Read(ref factory.Verifications));
    }

    [Fact]
    public async Task AuditLog_NeverContainsPasswordsTokensOrStamps()
    {
        var account = await TestAccounts.CreateAsync(factory);
        using var client = factory.CreateBrowserClient();
        await TestAccounts.LoginAsync(client, account.Email, "a-wrong-password-123");
        var success = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);
        var secrets = new[]
        {
            TestAccounts.Password,
            "a-wrong-password-123",
            TestAccounts.CookiePair(success, AuthCookieNames.AccessToken)!.Split('=', 2)[1],
            TestAccounts.CookiePair(success, AuthCookieNames.RefreshToken)!.Split('=', 2)[1],
            Single($"SELECT security_stamp FROM identity.users WHERE id = '{account.Id}'"),
            Single($"SELECT password_hash FROM identity.users WHERE id = '{account.Id}'"),
        };

        var stored = string.Join('\n', Rows(
            "SELECT action || '|' || coalesce(entity_id, '') || '|' || coalesce(user_agent, '') || '|' || coalesce(changes::text, '') || '|' || coalesce(metadata::text, '') FROM audit.audit_logs")
            .Select(row => row[0]));

        Assert.All(secrets, secret => Assert.DoesNotContain(secret, stored, StringComparison.Ordinal));
    }

    private async Task<(string Email, string Password, Guid? UserId, string Reason)> ArrangeFailureAsync(string scenario)
    {
        if (scenario == "unknown email")
        {
            return ($"nobody@{Guid.NewGuid():N}.example.com", TestAccounts.Password, null, "unknown_account"); // unique mask
        }

        var account = await TestAccounts.CreateAsync(
            factory,
            password: scenario == "no password" ? null : TestAccounts.Password,
            emailConfirmed: scenario != "unconfirmed email");
        var update = scenario switch
        {
            "locked" => "lockout_end = now() + interval '10 minutes'",
            "suspended" => "status = 'Suspended'",
            "suspended until later" => "status = 'Suspended', suspended_until = now() + interval '1 day'",
            "blocked" => "status = 'Blocked'",
            "disabled" => "status = 'Disabled'",
            "deleted" => "is_deleted = true, deleted_at = now()",
            _ => null,
        };
        if (update is not null)
        {
            await ExecuteAsync($"UPDATE identity.users SET {update} WHERE id = '{account.Id}'");
        }

        return scenario switch
        {
            "wrong password" => (account.Email, "not-the-password", account.Id, "invalid_password"),
            "locked" => (account.Email, TestAccounts.Password, account.Id, "locked_out"),
            "suspended" or "suspended until later" or "blocked" or "disabled" => (account.Email, TestAccounts.Password, account.Id, "account_inactive"),
            "deleted" => (account.Email, TestAccounts.Password, null, "unknown_account"),
            "unconfirmed email" => (account.Email, TestAccounts.Password, account.Id, "email_not_confirmed"),
            "no password" => (account.Email, TestAccounts.Password, account.Id, "no_password"),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };
    }

    private static string EmailMaskOf(string email) => LearningPlatform.Application.Common.Privacy.EmailMask.Mask(email);

    private static string Base64UrlToBase64(string value)
    {
        var base64 = value.Replace('-', '+').Replace('_', '/');
        return base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '=');
    }

    private async Task<HttpResponseMessage> GetWithCookieAsync(string path, string cookie)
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

    private string Single(string sql) => Assert.Single(Column(sql));

    private List<string> Column(string sql) => Rows(sql).Select(row => row[0]).ToList();

    private List<string[]> Rows(string sql)
    {
        using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        connection.Open();
        using var command = new NpgsqlCommand(sql, connection);
        using var reader = command.ExecuteReader();
        var rows = new List<string[]>();
        while (reader.Read())
        {
            var row = new string[reader.FieldCount];
            for (var i = 0; i < reader.FieldCount; i++)
            {
                row[i] = reader.IsDBNull(i) ? "<null>"
                    : reader.GetValue(i) is DateTime dt ? new DateTimeOffset(dt, TimeSpan.Zero).ToString("O", System.Globalization.CultureInfo.InvariantCulture)
                    : reader.GetValue(i) is DateTimeOffset dto ? dto.ToString("O", System.Globalization.CultureInfo.InvariantCulture)
                    : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture)!;
            }

            rows.Add(row);
        }

        return rows;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
