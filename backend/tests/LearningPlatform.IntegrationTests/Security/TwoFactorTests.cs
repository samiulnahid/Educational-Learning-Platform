using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Own disposable database for the S2.5 tests (they move the clock and lock accounts).</summary>
public sealed class TwoFactorApiFactory : AuthApiFactory;

/// <summary>
/// S2.5 (security-zone §2d): SuperAdmin TOTP 2FA against a disposable PostgreSQL database: the password-to-2FA step-up
/// without a session, enrollment, verification with the approved window and replay protection, recovery codes,
/// regeneration, lockout, session enforcement, CSRF/Origin, concurrency, and what is (never) stored, answered or audited.
/// </summary>
public sealed class TwoFactorTests(TwoFactorApiFactory factory) : IClassFixture<TwoFactorApiFactory>
{
    private const string MePath = "/api/v1/me";
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    // ---- Step-up: a correct SuperAdmin password creates no session ------------------------------------------------

    [Fact]
    public async Task SuperAdminPassword_Returns202WithAHardenedChallengeCookie_AndNoSession()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        using var client = factory.CreateBrowserClient();

        var response = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
        var body = await response.Content.ReadAsStringAsync();
        var challenge = JsonSerializer.Deserialize<TwoFactorChallengeResponse>(body, Web)!;
        Assert.Equal("setup", challenge.Step);
        Assert.InRange(challenge.ExpiresAt - factory.Clock.GetUtcNow(), TimeSpan.FromMinutes(4.9), TimeSpan.FromMinutes(5));

        var cookie = TestTwoFactor.Challenge(response)!;
        Assert.Equal(["httponly", "max-age=300", "path=/api/v1", "samesite=strict", "secure"], TestAccounts.CookieAttributes(response, AuthCookieNames.TwoFactorChallenge).Order());
        Assert.Null(TestAccounts.CookiePair(response, AuthCookieNames.AccessToken));
        Assert.Null(TestAccounts.CookiePair(response, AuthCookieNames.RefreshToken));
        Assert.DoesNotContain(cookie.Split('=', 2)[1], body, StringComparison.Ordinal);

        // No session; the challenge is stored only as the SHA-256 of the cookie value.
        Assert.Equal("0", Scalar($"SELECT count(*) FROM identity.sessions WHERE user_id = '{account.Id}'"));
        Assert.Equal("1", Scalar($"SELECT count(*) FROM identity.two_factor_challenges WHERE user_id = '{account.Id}' AND purpose = 'Setup' AND consumed_at IS NULL AND encode(token_hash, 'hex') = '{HashOf(cookie)}'"));
        Assert.Equal("auth.two_factor_required|setup", Scalar($"SELECT action || '|' || (metadata->>'step') FROM audit.audit_logs WHERE entity_id = '{account.Id}' ORDER BY id DESC LIMIT 1"));

        // The challenge is not a session: it opens no protected endpoint.
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(MePath, cookie)).StatusCode);
    }

    [Fact]
    public async Task OtherRoles_SignInExactlyAsBefore()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.AcademicAdmin);
        using var client = factory.CreateBrowserClient();

        var response = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(TestAccounts.CookiePair(response, AuthCookieNames.AccessToken));
        Assert.Null(TestTwoFactor.Challenge(response));
        Assert.Equal("f", Scalar($"SELECT mfa_verified::text::char FROM identity.sessions WHERE user_id = '{account.Id}'"));
    }

    // ---- Enrollment ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Enrollment_SetupThenEnable_StoresOnlyEncryptedSecretAndHashedCodes_AndRevokesEverySession()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var oldSession = await TestSessions.PasswordOnlyAsync(factory, account.Id, SystemRoles.SuperAdmin);
        using var client = factory.CreateBrowserClient();
        var login = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);

        var setup = await TestTwoFactor.PostAsync(client, TestTwoFactor.SetupPath, null, TestTwoFactor.Challenge(login));
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        var secret = (await setup.Content.ReadFromJsonAsync<TwoFactorSetupResponse>())!;
        Assert.Matches("^[A-Z2-7]{32}$", secret.Secret); // 160 bits, base32
        Assert.StartsWith("otpauth://totp/Learning%20Platform:", secret.OtpAuthUri, StringComparison.Ordinal);
        Assert.Contains($"secret={secret.Secret}&issuer=Learning%20Platform&algorithm=SHA1&digits=6&period=30", secret.OtpAuthUri, StringComparison.Ordinal);

        // The setup challenge was single-use: the original cookie no longer works, the rotated one does.
        Assert.Equal("auth.two_factor_challenge_invalid", await CodeOf(await TestTwoFactor.PostAsync(client, TestTwoFactor.SetupPath, null, TestTwoFactor.Challenge(login))));
        var afterSetup = TestTwoFactor.Challenge(setup)!;
        var pending = Scalar($"SELECT pending_secret FROM identity.two_factor_challenges WHERE encode(token_hash, 'hex') = '{HashOf(afterSetup)}'")!;
        Assert.DoesNotContain(secret.Secret, pending, StringComparison.Ordinal);

        // A wrong code continues with a fresh challenge (same expiry) and counts toward lockout.
        var wrong = await TestTwoFactor.PostAsync(client, TestTwoFactor.EnablePath, new TwoFactorEnableRequest(OtherCode(secret.Secret)), afterSetup);
        Assert.Equal("auth.two_factor_invalid", await CodeOf(wrong));
        Assert.Equal("1", Scalar($"SELECT access_failed_count FROM identity.users WHERE id = '{account.Id}'"));
        var retry = TestTwoFactor.Challenge(wrong)!;

        var enable = await TestTwoFactor.PostAsync(client, TestTwoFactor.EnablePath, new TwoFactorEnableRequest(TestTwoFactor.CodeAt(secret.Secret, factory.Clock.GetUtcNow())), retry);
        Assert.Equal(HttpStatusCode.OK, enable.StatusCode);
        var codes = (await enable.Content.ReadFromJsonAsync<RecoveryCodesResponse>())!.RecoveryCodes;
        Assert.Equal(10, codes.Distinct().Count());
        Assert.All(codes, code => Assert.Matches("^[A-Z2-7]{4}-[A-Z2-7]{4}-[A-Z2-7]{4}-[A-Z2-7]{4}$", code));
        Assert.StartsWith($"{AuthCookieNames.TwoFactorChallenge}=;", ClearedChallengeHeader(enable), StringComparison.Ordinal);

        // Stored: 2FA enabled, the secret only encrypted, the codes only hashed, the failure count cleared.
        Assert.Equal("t|0", Scalar($"SELECT two_factor_enabled::text::char || '|' || access_failed_count FROM identity.users WHERE id = '{account.Id}'"));
        var storedSecret = Scalar($"SELECT value FROM identity.user_tokens WHERE user_id = '{account.Id}' AND login_provider = 'LearningPlatform' AND name = 'TotpSecret'")!;
        Assert.DoesNotContain(secret.Secret, storedSecret, StringComparison.Ordinal);
        Assert.Equal("10", Scalar($"SELECT count(*) FROM identity.recovery_codes WHERE user_id = '{account.Id}' AND consumed_at IS NULL"));
        var hashes = Rows($"SELECT encode(code_hash, 'hex') FROM identity.recovery_codes WHERE user_id = '{account.Id}'").Select(r => r[0]).ToHashSet();
        Assert.All(codes, code => Assert.Contains(RecoveryHash(code), hashes));

        // S2.5-9: every session ended (including the pre-2FA one); no session was created.
        Assert.Equal("0", Scalar($"SELECT count(*) FROM identity.sessions WHERE user_id = '{account.Id}' AND revoked_at IS NULL"));
        Assert.Equal("two_factor_enabled", Scalar($"SELECT revoked_reason FROM identity.sessions WHERE id = '{oldSession.SessionId}'"));
        Assert.Null(TestAccounts.CookiePair(enable, AuthCookieNames.AccessToken));

        // The next sign-in verifies with the new secret and creates an MFA session.
        var signIn = await TestTwoFactor.SignInAsync(client, factory, account.Email, secret.Secret);
        Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
        var me = (await signIn.Content.ReadFromJsonAsync<MeResponse>())!;
        Assert.Equal(Permissions.All, me.Permissions);
        Assert.Equal("t", Scalar($"SELECT mfa_verified::text::char FROM identity.sessions WHERE id = '{me.Session.Id}'"));
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(MePath, TestAccounts.CookiePair(signIn, AuthCookieNames.AccessToken)!)).StatusCode);

        // Audit: the enrollment events, and nothing secret in any of the user's rows.
        Assert.Equal(
            ["auth.two_factor_required", "auth.two_factor_setup_started", "auth.two_factor_failed", "auth.two_factor_enabled", "auth.two_factor_required", "auth.sign_in"],
            Rows($"SELECT action FROM audit.audit_logs WHERE entity_id = '{account.Id}' ORDER BY id").Select(r => r[0]));
        Assert.Equal("enable|invalid_code", Scalar($"SELECT (metadata->>'step') || '|' || (metadata->>'reason') FROM audit.audit_logs WHERE entity_id = '{account.Id}' AND action = 'auth.two_factor_failed'"));
        Assert.Equal("1|10", Scalar($"SELECT (metadata->>'revokedSessions') || '|' || (metadata->>'codesIssued') FROM audit.audit_logs WHERE entity_id = '{account.Id}' AND action = 'auth.two_factor_enabled'"));
        AssertNoSecretsAudited(account.Id, [secret.Secret, .. codes, .. codes.Select(c => c.Replace("-", "", StringComparison.Ordinal)), afterSetup.Split('=', 2)[1]]);
    }

    [Fact]
    public async Task SetupAndVerify_RefuseTheOtherStepsChallenge_AndAnEnrolledAccountCannotEnrollAgain()
    {
        var notEnrolled = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrolled = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrollment = await TestTwoFactor.EnrollAsync(factory, enrolled.Id);
        using var client = factory.CreateBrowserClient();

        var setupChallenge = TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, notEnrolled.Email, TestAccounts.Password));
        var verifyChallenge = TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, enrolled.Email, TestAccounts.Password));

        Assert.Equal("auth.two_factor_challenge_invalid", await CodeOf(await TestTwoFactor.PostAsync(client, TestTwoFactor.VerifyPath, new TwoFactorVerifyRequest("123456", null), setupChallenge)));
        Assert.Equal("auth.two_factor_challenge_invalid", await CodeOf(await TestTwoFactor.PostAsync(client, TestTwoFactor.SetupPath, null, verifyChallenge)));
        Assert.Equal("auth.two_factor_challenge_invalid", await CodeOf(await TestTwoFactor.PostAsync(client, TestTwoFactor.EnablePath, new TwoFactorEnableRequest("123456"), verifyChallenge)));
        Assert.Equal("auth.two_factor_challenge_invalid", await CodeOf(await TestTwoFactor.PostAsync(client, TestTwoFactor.VerifyPath, new TwoFactorVerifyRequest("123456", null), null)));
        Assert.Equal("auth.two_factor_challenge_invalid", await CodeOf(await TestTwoFactor.PostAsync(client, TestTwoFactor.SetupPath, null, $"{AuthCookieNames.TwoFactorChallenge}=not-a-token")));
        Assert.NotNull(enrollment.Secret);
    }

    [Fact]
    public async Task Enable_WithoutSetup_ContinuesWithTwoFactorInvalid()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        using var client = factory.CreateBrowserClient();
        var challenge = TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password));

        var response = await TestTwoFactor.PostAsync(client, TestTwoFactor.EnablePath, new TwoFactorEnableRequest("123456"), challenge);

        Assert.Equal("auth.two_factor_invalid", await CodeOf(response));
        Assert.NotNull(TestTwoFactor.Challenge(response));
        Assert.Equal("f", Scalar($"SELECT two_factor_enabled::text::char FROM identity.users WHERE id = '{account.Id}'"));
    }

    // ---- Verification: window, replay, single use, expiry ----------------------------------------------------------

    [Fact]
    public async Task Verify_AcceptsExactlyOneStepEitherSide_AndNeverTheSameStepTwice()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrolled = await TestTwoFactor.EnrollAsync(factory, account.Id);
        using var client = factory.CreateBrowserClient();
        try
        {
            // Mid-step, so ±1 step is unambiguous.
            var start = DateTimeOffset.FromUnixTimeSeconds((TestTwoFactor.StepOf(factory.Clock.GetUtcNow()) + 10) * 30 + 15);
            factory.Clock.FreezeAt(start);
            var now = TestTwoFactor.StepOf(start);

            // ±2 steps are refused (and count toward lockout); the challenge rotates each time.
            var challenge = TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password));
            foreach (var offset in new[] { -2, 2 })
            {
                var refused = await Verify(client, TestTwoFactor.Code(enrolled.Secret, now + offset), challenge);
                Assert.Equal("auth.two_factor_invalid", await CodeOf(refused));
                challenge = TestTwoFactor.Challenge(refused);
            }

            // -1 is accepted.
            Assert.Equal(HttpStatusCode.OK, (await Verify(client, TestTwoFactor.Code(enrolled.Secret, now - 1), challenge)).StatusCode);

            // The same step again (a new sign-in) is a replay; an older step too.
            foreach (var step in new[] { now - 1, now - 2 })
            {
                var replay = await Verify(client, TestTwoFactor.Code(enrolled.Secret, step), TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password)));
                Assert.Equal("auth.two_factor_invalid", await CodeOf(replay));
            }

            Assert.Equal("auth.two_factor_failed|replayed_code", Scalar($"SELECT action || '|' || (metadata->>'reason') FROM audit.audit_logs WHERE entity_id = '{account.Id}' AND action = 'auth.two_factor_failed' AND metadata->>'reason' = 'replayed_code' LIMIT 1"));

            // +1 (a newer step) is accepted, with spaces in the code.
            var plusOne = TestTwoFactor.Code(enrolled.Secret, now + 1).Insert(3, " ");
            Assert.Equal(HttpStatusCode.OK, (await Verify(client, plusOne, TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password)))).StatusCode);
            Assert.Equal((now + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), Scalar($"SELECT two_factor_last_time_step FROM identity.users WHERE id = '{account.Id}'"));
        }
        finally
        {
            factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Challenge_IsSingleUse_ExpiresAfterFiveMinutes_AndDiesWithAStampChange()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrolled = await TestTwoFactor.EnrollAsync(factory, account.Id);
        using var client = factory.CreateBrowserClient();

        // Used once: reusing it after success fails.
        var login = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);
        factory.Clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(HttpStatusCode.OK, (await Verify(client, TestTwoFactor.CodeAt(enrolled.Secret, factory.Clock.GetUtcNow()), TestTwoFactor.Challenge(login))).StatusCode);
        factory.Clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal("auth.two_factor_challenge_invalid", await CodeOf(await Verify(client, TestTwoFactor.CodeAt(enrolled.Secret, factory.Clock.GetUtcNow()), TestTwoFactor.Challenge(login))));

        // Expired after 5 minutes, also when it was rotated (the expiry is absolute).
        var second = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);
        factory.Clock.Advance(TimeSpan.FromSeconds(30));
        var rotated = await Verify(client, OtherCode(enrolled.Secret), TestTwoFactor.Challenge(second));
        Assert.Equal("auth.two_factor_invalid", await CodeOf(rotated));
        factory.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal("auth.two_factor_challenge_invalid", await CodeOf(await Verify(client, TestTwoFactor.CodeAt(enrolled.Secret, factory.Clock.GetUtcNow()), TestTwoFactor.Challenge(rotated))));

        // A newer sign-in supersedes an older challenge.
        var older = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);
        _ = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);
        factory.Clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal("auth.two_factor_challenge_invalid", await CodeOf(await Verify(client, TestTwoFactor.CodeAt(enrolled.Secret, factory.Clock.GetUtcNow()), TestTwoFactor.Challenge(older))));

        // A security-stamp change (e.g. a password reset elsewhere) invalidates a challenge.
        var stamped = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);
        Execute($"UPDATE identity.users SET security_stamp = 'changed-{Guid.NewGuid():N}' WHERE id = '{account.Id}'");
        factory.Clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal("auth.two_factor_challenge_invalid", await CodeOf(await Verify(client, TestTwoFactor.CodeAt(enrolled.Secret, factory.Clock.GetUtcNow()), TestTwoFactor.Challenge(stamped))));
    }

    [Fact]
    public async Task FailedCodes_CountTowardLockout_AndTheLockingAttemptEndsTheFlow()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrolled = await TestTwoFactor.EnrollAsync(factory, account.Id);
        using var client = factory.CreateBrowserClient();
        var challenge = TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password));

        HttpResponseMessage response = null!;
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            response = await Verify(client, OtherCode(enrolled.Secret), challenge);
            challenge = TestTwoFactor.Challenge(response);
            if (attempt < 5)
            {
                Assert.Equal("auth.two_factor_invalid", await CodeOf(response));
            }
        }

        Assert.Equal("auth.two_factor_challenge_invalid", await CodeOf(response));
        Assert.StartsWith($"{AuthCookieNames.TwoFactorChallenge}=;", ClearedChallengeHeader(response), StringComparison.Ordinal);
        Assert.Equal("t", Scalar($"SELECT (lockout_end > now())::text::char FROM identity.users WHERE id = '{account.Id}'"));
        Assert.Equal("failed_two_factor", Scalar($"SELECT metadata->>'source' FROM audit.audit_logs WHERE entity_id = '{account.Id}' AND action = 'auth.lockout'"));

        // Locked: even the correct password is the generic failure now.
        Assert.Equal(HttpStatusCode.Unauthorized, (await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password)).StatusCode);
    }

    // ---- Recovery codes --------------------------------------------------------------------------------------------

    [Fact]
    public async Task RecoveryCode_SignsInOnce_RevokesOtherSessions_AndIsConsumed()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrolled = await TestTwoFactor.EnrollAsync(factory, account.Id);
        var other = await TestSessions.AddSessionAsync(factory, account.Id, SystemRoles.SuperAdmin);
        using var client = factory.CreateBrowserClient();
        var code = enrolled.RecoveryCodes[3].ToLowerInvariant().Replace("-", " ", StringComparison.Ordinal); // case, spaces

        var response = await TestTwoFactor.PostAsync(
            client, TestTwoFactor.VerifyPath, new TwoFactorVerifyRequest(null, code),
            TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = (await response.Content.ReadFromJsonAsync<MeResponse>())!;
        Assert.Equal("recovery_code_used", Scalar($"SELECT revoked_reason FROM identity.sessions WHERE id = '{other.SessionId}'"));
        Assert.Equal("1", Scalar($"SELECT count(*) FROM identity.sessions WHERE user_id = '{account.Id}' AND revoked_at IS NULL"));
        Assert.Equal("t", Scalar($"SELECT mfa_verified::text::char FROM identity.sessions WHERE id = '{me.Session.Id}'"));
        Assert.Equal("9", Scalar($"SELECT count(*) FROM identity.recovery_codes WHERE user_id = '{account.Id}' AND consumed_at IS NULL"));
        Assert.Equal("9|1", Scalar($"SELECT (metadata->>'remainingCodes') || '|' || (metadata->>'revokedSessions') FROM audit.audit_logs WHERE entity_id = '{account.Id}' AND action = 'auth.recovery_code_used'"));
        Assert.Equal("pwd+recovery_code", Scalar($"SELECT metadata->>'method' FROM audit.audit_logs WHERE entity_id = '{account.Id}' AND action = 'auth.sign_in'"));

        // Used once only.
        var again = await TestTwoFactor.PostAsync(
            client, TestTwoFactor.VerifyPath, new TwoFactorVerifyRequest(null, enrolled.RecoveryCodes[3]),
            TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password)));
        Assert.Equal("auth.two_factor_invalid", await CodeOf(again));
        AssertNoSecretsAudited(account.Id, [.. enrolled.RecoveryCodes, enrolled.Secret]);
    }

    [Fact]
    public async Task ConcurrentConsumptionOfOneRecoveryCode_SucceedsExactlyOnce()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrolled = await TestTwoFactor.EnrollAsync(factory, account.Id);

        // Separate scopes and transactions racing on the same code (the HTTP flow allows only one challenge at a time).
        async Task<int?> ConsumeAsync()
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var accounts = scope.ServiceProvider.GetRequiredService<LearningPlatform.Application.Identity.TwoFactor.ITwoFactorAccountService>();
            return await scope.ServiceProvider.GetRequiredService<LearningPlatform.Application.Common.Abstractions.ITransactionRunner>().ExecuteAsync(async token =>
            {
                await accounts.LockAsync(account.Id, token);
                return await accounts.ConsumeRecoveryCodeAsync(account.Id, enrolled.RecoveryCodes[0], token);
            });
        }

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => ConsumeAsync()));

        Assert.Equal([9], results.Where(r => r is not null).Select(r => r!.Value));
        Assert.Equal("9", Scalar($"SELECT count(*) FROM identity.recovery_codes WHERE user_id = '{account.Id}' AND consumed_at IS NULL"));
    }

    [Fact]
    public async Task ConcurrentVerificationsOfOneChallenge_CreateExactlyOneSession()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrolled = await TestTwoFactor.EnrollAsync(factory, account.Id);
        using var client = factory.CreateBrowserClient();
        var challenge = TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password));
        factory.Clock.Advance(TimeSpan.FromSeconds(30));
        var code = TestTwoFactor.CodeAt(enrolled.Secret, factory.Clock.GetUtcNow());

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Verify(client, code, challenge)));

        Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal("1", Scalar($"SELECT count(*) FROM identity.sessions WHERE user_id = '{account.Id}'"));
    }

    [Fact]
    public async Task Regeneration_NeedsPasswordAndCode_AndInvalidatesEveryEarlierCode()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrolled = await TestTwoFactor.EnrollAsync(factory, account.Id);
        using var client = factory.CreateBrowserClient();
        var session = TestAccounts.CookiePair(await TestTwoFactor.SignInAsync(client, factory, account.Email, enrolled.Secret), AuthCookieNames.AccessToken)!;
        factory.Clock.Advance(TimeSpan.FromSeconds(30));
        var code = TestTwoFactor.CodeAt(enrolled.Secret, factory.Clock.GetUtcNow());

        Assert.Equal("auth.password_incorrect", await CodeOf(await TestTwoFactor.PostAsync(client, TestTwoFactor.RecoveryCodesPath, new RegenerateRecoveryCodesRequest("wrong-password-123", code), session)));
        Assert.Equal("auth.two_factor_invalid", await CodeOf(await TestTwoFactor.PostAsync(client, TestTwoFactor.RecoveryCodesPath, new RegenerateRecoveryCodesRequest(TestAccounts.Password, OtherCode(enrolled.Secret)), session)));
        Assert.Equal("2", Scalar($"SELECT access_failed_count FROM identity.users WHERE id = '{account.Id}'"));

        var response = await TestTwoFactor.PostAsync(client, TestTwoFactor.RecoveryCodesPath, new RegenerateRecoveryCodesRequest(TestAccounts.Password, code), session);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var fresh = (await response.Content.ReadFromJsonAsync<RecoveryCodesResponse>())!.RecoveryCodes;
        Assert.Equal(10, fresh.Count);
        Assert.Empty(fresh.Intersect(enrolled.RecoveryCodes));
        Assert.Equal("10", Scalar($"SELECT count(*) FROM identity.recovery_codes WHERE user_id = '{account.Id}'"));
        Assert.Equal("10|10", Scalar($"SELECT (metadata->>'codesIssued') || '|' || (metadata->>'codesRemoved') FROM audit.audit_logs WHERE entity_id = '{account.Id}' AND action = 'auth.recovery_codes_regenerated'"));

        // The same code is now a replay; an old recovery code no longer signs in; a new one does.
        Assert.Equal("auth.two_factor_invalid", await CodeOf(await TestTwoFactor.PostAsync(client, TestTwoFactor.RecoveryCodesPath, new RegenerateRecoveryCodesRequest(TestAccounts.Password, code), session)));
        var old = await TestTwoFactor.PostAsync(client, TestTwoFactor.VerifyPath, new TwoFactorVerifyRequest(null, enrolled.RecoveryCodes[0]), TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password)));
        Assert.Equal("auth.two_factor_invalid", await CodeOf(old));
        var newOne = await TestTwoFactor.PostAsync(client, TestTwoFactor.VerifyPath, new TwoFactorVerifyRequest(null, fresh[0]), TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password)));
        Assert.Equal(HttpStatusCode.OK, newOne.StatusCode);
        AssertNoSecretsAudited(account.Id, [.. fresh, enrolled.Secret, TestAccounts.Password]);
    }

    // ---- Authorization matrix, CSRF and Origin -----------------------------------------------------------------------

    [Fact]
    public async Task AuthorizationMatrix_OfTheNewEndpoints()
    {
        using var client = factory.CreateBrowserClient();
        var body = new RegenerateRecoveryCodesRequest(TestAccounts.Password, "123456");

        // Anonymous: no challenge → challenge invalid; regeneration → 401.
        foreach (var path in new[] { TestTwoFactor.SetupPath, TestTwoFactor.EnablePath, TestTwoFactor.VerifyPath })
        {
            object? payload = path == TestTwoFactor.SetupPath ? null : path == TestTwoFactor.EnablePath ? new TwoFactorEnableRequest("123456") : new TwoFactorVerifyRequest("123456", null);
            Assert.Equal("auth.two_factor_challenge_invalid", await CodeOf(await TestTwoFactor.PostAsync(client, path, payload, null)));
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await TestTwoFactor.PostAsync(client, TestTwoFactor.RecoveryCodesPath, body, null)).StatusCode);

        // Other roles: a session is no challenge, and regeneration is forbidden.
        foreach (var role in new[] { SystemRoles.AcademicAdmin, SystemRoles.Marketing, SystemRoles.Student })
        {
            var signedIn = await TestSessions.CreateAsync(factory, role);
            Assert.Equal("auth.two_factor_challenge_invalid", await CodeOf(await TestTwoFactor.PostAsync(client, TestTwoFactor.SetupPath, null, signedIn.Cookie)));
            Assert.Equal("auth.forbidden", await CodeOf(await TestTwoFactor.PostAsync(client, TestTwoFactor.RecoveryCodesPath, body, signedIn.Cookie)));
        }

        // A password-only SuperAdmin session is refused outright (401).
        var superAdmin = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var passwordOnly = await TestSessions.PasswordOnlyAsync(factory, superAdmin.Id, SystemRoles.SuperAdmin);
        Assert.Equal(HttpStatusCode.Unauthorized, (await TestTwoFactor.PostAsync(client, TestTwoFactor.RecoveryCodesPath, body, passwordOnly.Cookie)).StatusCode);

        // Validation: exactly one of code and recovery code.
        Assert.Equal("validation.failed", await CodeOf(await TestTwoFactor.PostAsync(client, TestTwoFactor.VerifyPath, new TwoFactorVerifyRequest("123456", "ABCD-EFGH-IJKL-MNOP"), null)));
        Assert.Equal("validation.failed", await CodeOf(await TestTwoFactor.PostAsync(client, TestTwoFactor.VerifyPath, new TwoFactorVerifyRequest(null, null), null)));
    }

    [Fact]
    public async Task NewEndpoints_RequireTheFrontendOriginAndACsrfToken()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        using var browser = factory.CreateBrowserClient();
        var challenge = TestTwoFactor.Challenge(await TestAccounts.LoginAsync(browser, account.Email, TestAccounts.Password))!;
        using var plain = factory.CreateDefaultClient(TestFrontend.BaseAddress);

        var session = await TestSessions.CreateAsync(factory);
        foreach (var path in new[] { TestTwoFactor.VerifyPath, TestTwoFactor.SetupPath, TestTwoFactor.EnablePath, TestTwoFactor.RecoveryCodesPath })
        {
            // The challenge for the challenge-based steps; a signed-in SuperAdmin session for regeneration.
            var cookie = path == TestTwoFactor.RecoveryCodesPath ? session.Cookie : challenge;
            using var noCsrf = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new { code = "123456" }) };
            noCsrf.Headers.Add("Cookie", cookie);
            noCsrf.Headers.Add("Origin", TestFrontend.Origin);
            Assert.Equal("auth.csrf_invalid", await CodeOf(await plain.SendAsync(noCsrf)));

            using var foreign = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new { code = "123456" }) };
            foreign.Headers.Add("Cookie", cookie);
            foreign.Headers.Add("Origin", "https://evil.example");
            Assert.Equal("auth.origin_invalid", await CodeOf(await browser.SendAsync(foreign)));
        }

        // The challenge survived: none of the refused requests consumed it.
        Assert.Equal("1", Scalar($"SELECT count(*) FROM identity.two_factor_challenges WHERE user_id = '{account.Id}' AND consumed_at IS NULL"));
    }

    // ---- Session enforcement -----------------------------------------------------------------------------------------

    [Fact]
    public async Task SuperAdminSessions_WithoutSecondFactor_OrAfter2FaWasDisabled_AreRefused_AlsoAtRefresh()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var passwordOnly = await TestSessions.PasswordOnlyAsync(factory, account.Id, SystemRoles.SuperAdmin);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(MePath, passwordOnly.Cookie)).StatusCode);

        // Refresh of a pre-2FA session family is refused and revokes it.
        string refreshToken = await AddRefreshTokenAsync(passwordOnly.SessionId);
        using var client = factory.CreateBrowserClient();
        var refresh = await TestTwoFactor.PostAsync(client, "/api/v1/auth/refresh", null, $"{AuthCookieNames.RefreshToken}={refreshToken}");
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        Assert.Equal("two_factor_required", Scalar($"SELECT revoked_reason FROM identity.sessions WHERE id = '{passwordOnly.SessionId}'"));

        // An MFA session stops working once the user's 2FA is no longer enabled.
        var enrolled = await TestTwoFactor.EnrollAsync(factory, account.Id);
        using var browser = factory.CreateBrowserClient();
        var access = TestAccounts.CookiePair(await TestTwoFactor.SignInAsync(browser, factory, account.Email, enrolled.Secret), AuthCookieNames.AccessToken)!;
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(MePath, access)).StatusCode);
        Execute($"UPDATE identity.users SET two_factor_enabled = false WHERE id = '{account.Id}'");
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(MePath, access)).StatusCode);
    }

    // ---- Review corrections H1, M1, L1, L2, L3 ------------------------------------------------------------------------

    [Fact]
    public async Task H1_PasswordSignInsCannotResetTheSecondFactorLockout()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrolled = await TestTwoFactor.EnrollAsync(factory, account.Id);
        using var client = factory.CreateBrowserClient();

        // 1-2: correct password, then four wrong codes.
        var challenge = TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password));
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var wrong = await Verify(client, OtherCode(enrolled.Secret), challenge);
            Assert.Equal("auth.two_factor_invalid", await CodeOf(wrong));
            challenge = TestTwoFactor.Challenge(wrong);
        }

        Assert.Equal("4", Scalar($"SELECT access_failed_count FROM identity.users WHERE id = '{account.Id}'"));

        // 3: the correct password again does not clear the count.
        var again = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);
        Assert.Equal(HttpStatusCode.Accepted, again.StatusCode);
        Assert.Equal("4", Scalar($"SELECT access_failed_count FROM identity.users WHERE id = '{account.Id}'"));

        // 4-5: the fifth wrong code in total locks the account and ends the flow.
        var fifth = await Verify(client, OtherCode(enrolled.Secret), TestTwoFactor.Challenge(again));
        Assert.Equal("auth.two_factor_challenge_invalid", await CodeOf(fifth));
        Assert.Equal("t", Scalar($"SELECT (lockout_end > now())::text::char FROM identity.users WHERE id = '{account.Id}'"));
        var lockoutEnd = Scalar($"SELECT lockout_end::text FROM identity.users WHERE id = '{account.Id}'");

        // 6: another correct password neither bypasses nor resets the lockout.
        Assert.Equal(HttpStatusCode.Unauthorized, (await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password)).StatusCode);
        Assert.Equal(lockoutEnd, Scalar($"SELECT lockout_end::text FROM identity.users WHERE id = '{account.Id}'"));
        Assert.Equal("0", Scalar($"SELECT count(*) FROM identity.sessions WHERE user_id = '{account.Id}'"));
    }

    [Fact]
    public async Task H1_SuccessfulSecondFactor_ClearsTheFailureCount()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrolled = await TestTwoFactor.EnrollAsync(factory, account.Id);
        using var client = factory.CreateBrowserClient();
        var challenge = TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password));
        for (var attempt = 0; attempt < 2; attempt++)
        {
            challenge = TestTwoFactor.Challenge(await Verify(client, OtherCode(enrolled.Secret), challenge));
        }

        Assert.Equal("2", Scalar($"SELECT access_failed_count FROM identity.users WHERE id = '{account.Id}'"));
        factory.Clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(HttpStatusCode.OK, (await Verify(client, TestTwoFactor.CodeAt(enrolled.Secret, factory.Clock.GetUtcNow()), challenge)).StatusCode);
        Assert.Equal("0", Scalar($"SELECT access_failed_count FROM identity.users WHERE id = '{account.Id}'"));
    }

    [Fact]
    public async Task M1_LastLogin_IsRecordedOnlyAfterTheSecondFactor_ForSuperAdmin_AndAsBeforeForOtherRoles()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrolled = await TestTwoFactor.EnrollAsync(factory, account.Id);
        using var client = factory.CreateBrowserClient();
        string? LastLogin() => Scalar($"SELECT coalesce(last_login_at::text, '') FROM identity.users WHERE id = '{account.Id}'");

        var challenge = TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password));
        Assert.Equal("", LastLogin());
        challenge = TestTwoFactor.Challenge(await Verify(client, OtherCode(enrolled.Secret), challenge));
        Assert.Equal("", LastLogin());

        factory.Clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(HttpStatusCode.OK, (await Verify(client, TestTwoFactor.CodeAt(enrolled.Secret, factory.Clock.GetUtcNow()), challenge)).StatusCode);
        Assert.NotEqual("", LastLogin());
        Assert.Equal("t", Scalar($"SELECT (abs(extract(epoch FROM last_login_at - '{factory.Clock.GetUtcNow():O}'::timestamptz)) < 5)::text::char FROM identity.users WHERE id = '{account.Id}'"));

        // A failed recovery code changes nothing either.
        var before = LastLogin();
        var recoveryChallenge = TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password));
        Assert.Equal("auth.two_factor_invalid", await CodeOf(await TestTwoFactor.PostAsync(client, TestTwoFactor.VerifyPath, new TwoFactorVerifyRequest(null, "AAAA-BBBB-CCCC-DDDD"), recoveryChallenge)));
        Assert.Equal(before, LastLogin());

        // Other roles: recorded at the password step, as before.
        var academic = await TestAccounts.CreateAsync(factory, SystemRoles.AcademicAdmin);
        Assert.Equal(HttpStatusCode.OK, (await TestAccounts.LoginAsync(client, academic.Email, TestAccounts.Password)).StatusCode);
        Assert.Equal("t", Scalar($"SELECT (last_login_at IS NOT NULL)::text::char FROM identity.users WHERE id = '{academic.Id}'"));
    }

    [Fact]
    public async Task L1_TooLittleLifetimeLeft_EndsTheFlowSafely_OtherwiseTheRotationKeepsTheAbsoluteExpiry()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrolled = await TestTwoFactor.EnrollAsync(factory, account.Id);
        var notEnrolled = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        using var client = factory.CreateBrowserClient();
        try
        {
            // Two seconds left: a wrong code rotates, and the replacement keeps exactly the original expiry.
            var login = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);
            var expiresAt = (await login.Content.ReadFromJsonAsync<TwoFactorChallengeResponse>())!.ExpiresAt;
            var original = Scalar($"SELECT expires_at::text FROM identity.two_factor_challenges WHERE encode(token_hash, 'hex') = '{HashOf(TestTwoFactor.Challenge(login)!)}'");
            factory.Clock.FreezeAt(expiresAt.AddSeconds(-2));
            var rotated = await Verify(client, OtherCode(enrolled.Secret), TestTwoFactor.Challenge(login));
            Assert.Equal("auth.two_factor_invalid", await CodeOf(rotated));
            Assert.Equal(original, Scalar($"SELECT expires_at::text FROM identity.two_factor_challenges WHERE encode(token_hash, 'hex') = '{HashOf(TestTwoFactor.Challenge(rotated)!)}'"));

            // Half a second left: still valid to consume, too short to rotate: the safe challenge_invalid, not a 500.
            factory.Clock.FreezeAt(expiresAt.AddMilliseconds(-500));
            var ending = await Verify(client, OtherCode(enrolled.Secret), TestTwoFactor.Challenge(rotated));
            Assert.Equal(HttpStatusCode.BadRequest, ending.StatusCode);
            Assert.Equal("auth.two_factor_challenge_invalid", await CodeOf(ending));
            Assert.StartsWith($"{AuthCookieNames.TwoFactorChallenge}=;", ClearedChallengeHeader(ending), StringComparison.Ordinal);
            Assert.Equal("2", Scalar($"SELECT access_failed_count FROM identity.users WHERE id = '{account.Id}'")); // still counted
            Assert.Equal("0", Scalar($"SELECT count(*) FROM identity.two_factor_challenges WHERE user_id = '{account.Id}' AND consumed_at IS NULL"));

            // The setup step behaves the same.
            factory.Clock.Reset();
            var setupLogin = await TestAccounts.LoginAsync(client, notEnrolled.Email, TestAccounts.Password);
            var setupExpiry = (await setupLogin.Content.ReadFromJsonAsync<TwoFactorChallengeResponse>())!.ExpiresAt;
            factory.Clock.FreezeAt(setupExpiry.AddMilliseconds(-500));
            var setup = await TestTwoFactor.PostAsync(client, TestTwoFactor.SetupPath, null, TestTwoFactor.Challenge(setupLogin));
            Assert.Equal("auth.two_factor_challenge_invalid", await CodeOf(setup));
            Assert.DoesNotContain("otpauth", await setup.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
        finally
        {
            factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task L2_UnauthenticatedFailures_HaveNoActor_ButRegenerationFailuresDo()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrolled = await TestTwoFactor.EnrollAsync(factory, account.Id);
        using var client = factory.CreateBrowserClient();

        var challenge = TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password));
        Assert.Equal("auth.two_factor_invalid", await CodeOf(await Verify(client, OtherCode(enrolled.Secret), challenge)));
        Assert.Equal(
            "||user|verify|invalid_code",
            Scalar($"SELECT coalesce(actor_user_id::text, '') || '|' || coalesce(actor_role, '') || '|' || entity_type || '|' || (metadata->>'step') || '|' || (metadata->>'reason') FROM audit.audit_logs WHERE entity_id = '{account.Id}' AND action = 'auth.two_factor_failed'"));

        var session = TestAccounts.CookiePair(await TestTwoFactor.SignInAsync(client, factory, account.Email, enrolled.Secret), AuthCookieNames.AccessToken)!;
        Assert.Equal("auth.two_factor_invalid", await CodeOf(await TestTwoFactor.PostAsync(client, TestTwoFactor.RecoveryCodesPath, new RegenerateRecoveryCodesRequest(TestAccounts.Password, OtherCode(enrolled.Secret)), session)));
        Assert.Equal(
            $"{account.Id}|SuperAdmin",
            Scalar($"SELECT actor_user_id::text || '|' || actor_role FROM audit.audit_logs WHERE entity_id = '{account.Id}' AND action = 'auth.two_factor_failed' AND metadata->>'step' = 'regenerate'"));
        AssertNoSecretsAudited(account.Id, [enrolled.Secret, challenge!.Split('=', 2)[1], .. enrolled.RecoveryCodes]);
    }

    [Fact]
    public async Task L3_UnreadableSecret_FailsClosed_WithoutCountingAFailure_AndRecoveryStillWorks()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrolled = await TestTwoFactor.EnrollAsync(factory, account.Id);
        var session = await TestSessions.AddSessionAsync(factory, account.Id, SystemRoles.SuperAdmin);
        using var client = factory.CreateBrowserClient();

        // The stored payload can no longer be decrypted (as after a lost key): a damaged payload simulates it.
        Execute($"UPDATE identity.user_tokens SET value = 'CfDJ8-not-a-readable-payload' WHERE user_id = '{account.Id}' AND name = 'TotpSecret'");

        factory.Clock.Advance(TimeSpan.FromSeconds(30));
        var challenge = TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password));
        var refused = await Verify(client, TestTwoFactor.CodeAt(enrolled.Secret, factory.Clock.GetUtcNow()), challenge);
        Assert.Equal("auth.two_factor_invalid", await CodeOf(refused));
        Assert.Equal("0", Scalar($"SELECT access_failed_count FROM identity.users WHERE id = '{account.Id}'"));
        Assert.Equal("secret_unavailable", Scalar($"SELECT metadata->>'reason' FROM audit.audit_logs WHERE entity_id = '{account.Id}' AND action = 'auth.two_factor_failed'"));
        Assert.Equal("0", Scalar($"SELECT count(*) FROM identity.sessions WHERE user_id = '{account.Id}' AND id <> '{session.SessionId}'"));

        // Regeneration fails closed the same way, without counting.
        Assert.Equal("auth.two_factor_invalid", await CodeOf(await TestTwoFactor.PostAsync(client, TestTwoFactor.RecoveryCodesPath, new RegenerateRecoveryCodesRequest(TestAccounts.Password, TestTwoFactor.CodeAt(enrolled.Secret, factory.Clock.GetUtcNow())), session.Cookie)));
        Assert.Equal("0", Scalar($"SELECT access_failed_count FROM identity.users WHERE id = '{account.Id}'"));

        // The recovery path still works with the rotated challenge.
        var recovered = await TestTwoFactor.PostAsync(client, TestTwoFactor.VerifyPath, new TwoFactorVerifyRequest(null, enrolled.RecoveryCodes[0]), TestTwoFactor.Challenge(refused));
        Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
    }

    // ---- Helpers -------------------------------------------------------------------------------------------------

    private static Task<HttpResponseMessage> Verify(HttpClient client, string code, string? challenge) =>
        TestTwoFactor.PostAsync(client, TestTwoFactor.VerifyPath, new TwoFactorVerifyRequest(code, null), challenge);

    /// <summary>A well-formed code that is none of the accepted ones (current step ±1, and the two around).</summary>
    private string OtherCode(string secret)
    {
        var now = TestTwoFactor.StepOf(factory.Clock.GetUtcNow());
        var taken = Enumerable.Range(-3, 7).Select(offset => TestTwoFactor.Code(secret, now + offset)).ToHashSet();
        return Enumerable.Range(0, 1000).Select(i => i.ToString("D6", System.Globalization.CultureInfo.InvariantCulture)).First(c => !taken.Contains(c));
    }

    private static async Task<string?> CodeOf(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrEmpty(text))
        {
            return $"http.{(int)response.StatusCode}";
        }

        using var json = JsonDocument.Parse(text);
        return json.RootElement.TryGetProperty("code", out var code) ? code.GetString() : $"http.{(int)response.StatusCode}";
    }

    private static string ClearedChallengeHeader(HttpResponseMessage response) =>
        response.Headers.GetValues("Set-Cookie").Single(v => v.StartsWith(AuthCookieNames.TwoFactorChallenge + "=", StringComparison.Ordinal));

    private async Task<HttpResponseMessage> GetAsync(string path, string cookie)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", cookie);
        return await client.SendAsync(request);
    }

    private async Task<string> AddRefreshTokenAsync(Guid sessionId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var sessions = scope.ServiceProvider.GetRequiredService<LearningPlatform.Application.Identity.Authentication.ISessionStore>();
        return await scope.ServiceProvider.GetRequiredService<LearningPlatform.Application.Common.Abstractions.ITransactionRunner>()
            .ExecuteAsync(token => sessions.AddRefreshTokenAsync(sessionId, factory.Clock.GetUtcNow().AddDays(14), token));
    }

    /// <summary>The hex SHA-256 of a cookie's opaque value (how challenges and refresh tokens are stored).</summary>
    private static string HashOf(string cookiePair)
    {
        var value = cookiePair.Split('=', 2)[1].Replace('-', '+').Replace('_', '/');
        return Convert.ToHexStringLower(SHA256.HashData(Convert.FromBase64String(value.PadRight(value.Length + (4 - value.Length % 4) % 4, '='))));
    }

    private static string RecoveryHash(string code) =>
        Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(code.Replace("-", "", StringComparison.Ordinal).ToUpperInvariant())));

    private void AssertNoSecretsAudited(Guid userId, IEnumerable<string> secrets)
    {
        var rows = string.Join('\n', Rows($"SELECT coalesce(changes::text, '') || coalesce(metadata::text, '') || coalesce(user_agent, '') FROM audit.audit_logs WHERE entity_id = '{userId}' OR actor_user_id = '{userId}'").Select(r => r[0]));
        foreach (var secret in secrets)
        {
            Assert.DoesNotContain(secret, rows, StringComparison.OrdinalIgnoreCase);
        }
    }

    private string? Scalar(string sql)
    {
        using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        connection.Open();
        using var command = new NpgsqlCommand(sql, connection);
        var value = command.ExecuteScalar();
        return value is null or DBNull ? null : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
    }

    private void Execute(string sql)
    {
        using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        connection.Open();
        using var command = new NpgsqlCommand(sql, connection);
        command.ExecuteNonQuery();
    }

    private List<string[]> Rows(string sql)
    {
        using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        connection.Open();
        using var command = new NpgsqlCommand(sql, connection);
        using var reader = command.ExecuteReader();
        var rows = new List<string[]>();
        while (reader.Read())
        {
            rows.Add(Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? string.Empty : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture)!).ToArray());
        }

        return rows;
    }
}
