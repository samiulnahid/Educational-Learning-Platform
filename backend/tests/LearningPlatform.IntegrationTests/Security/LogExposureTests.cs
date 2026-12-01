using System.Net;
using System.Net.Http.Json;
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

/// <summary>
/// A host on a disposable database whose every log event goes to the console (see <see cref="LogExposureTests"/>);
/// account emails are captured (S1.4c).
/// </summary>
public sealed class LogCaptureApiFactory : AuthApiFactory
{
    public CapturingEmailSender Emails { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services.AddSingleton<IEmailSender>(Emails));
    }
}

/// <summary>
/// S1.3g: no secret reaches the application logs during a full authentication lifecycle: passwords,
/// access and refresh tokens, cookie values, the security stamp, the password hash, the JWT signing key
/// or the certificate password; nor (S1.4c) an account token or the link of its email; nor (S2.5) a two-factor challenge,
/// TOTP secret, its encrypted payload or a recovery code. Runs its own host with every log event captured from the console.
/// </summary>
[Collection(ConsoleCapture.Name)]
public sealed class LogExposureTests
{
    [Fact]
    public async Task FullAuthenticationLifecycle_LeaksNoSecretsIntoTheLogs()
    {
        var originalOut = Console.Out;
        var captured = new StringWriter();
        var secrets = new List<string> { TestAccounts.Password, "wrong-password-for-log-test", TestJwt.SigningKey, TestCertificates.Shared.Password };
        Console.SetOut(TextWriter.Synchronized(captured));

        // Every log event (Verbose, including EF SQL and ASP.NET Core debug logs) to the console, for the host
        // built below only. This collection never runs in parallel with other tests.
        var logging = new Dictionary<string, string>
        {
            ["Serilog__WriteTo__0__Name"] = "Console",
            ["Serilog__MinimumLevel__Default"] = "Verbose",
            ["Serilog__MinimumLevel__Override__Microsoft"] = "Debug",
            ["Serilog__MinimumLevel__Override__Microsoft.EntityFrameworkCore.Database.Command"] = "Information",
            ["Serilog__MinimumLevel__Override__System"] = "Debug",
        };
        foreach (var (name, value) in logging)
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        try
        {
            var factory = new LogCaptureApiFactory();
            await ((IAsyncLifetime)factory).InitializeAsync();
            try
            {
                var account = await TestAccounts.CreateAsync(factory, SystemRoles.Student);
                using var client = factory.CreateBrowserClient();

                await TestAccounts.LoginAsync(client, $"unknown@{Guid.NewGuid():N}.example.com", "wrong-password-for-log-test");
                await TestAccounts.LoginAsync(client, account.Email, "wrong-password-for-log-test");
                var login = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);
                Assert.Equal(HttpStatusCode.OK, login.StatusCode);
                var access = TestAccounts.CookiePair(login, AuthCookieNames.AccessToken)!;
                var refresh = TestAccounts.CookiePair(login, AuthCookieNames.RefreshToken)!;
                secrets.Add(access.Split('=', 2)[1]);
                secrets.Add(refresh.Split('=', 2)[1]);

                Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Get, "/api/v1/me", access)).StatusCode);
                using (var language = new HttpRequestMessage(HttpMethod.Put, "/api/v1/me/language") { Content = JsonContent.Create(new UpdateLanguageRequest("en")) })
                {
                    language.Headers.Add("Cookie", access);
                    Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(language)).StatusCode);
                }

                var rotated = await Send(client, HttpMethod.Post, "/api/v1/auth/refresh", refresh);
                Assert.Equal(HttpStatusCode.NoContent, rotated.StatusCode);
                var newAccess = TestAccounts.CookiePair(rotated, AuthCookieNames.AccessToken)!;
                var newRefresh = TestAccounts.CookiePair(rotated, AuthCookieNames.RefreshToken)!;
                secrets.Add(newAccess.Split('=', 2)[1]);
                secrets.Add(newRefresh.Split('=', 2)[1]);

                factory.Clock.Advance(TimeSpan.FromMinutes(1));
                Assert.Equal(HttpStatusCode.Unauthorized, (await Send(client, HttpMethod.Post, "/api/v1/auth/refresh", refresh)).StatusCode); // replay
                Assert.Equal(HttpStatusCode.NoContent, (await Send(client, HttpMethod.Post, "/api/v1/auth/logout", $"{newAccess}; {newRefresh}")).StatusCode);

                var db = new TestDatabase(factory.PostgresConnectionString);
                secrets.Add(db.Single($"SELECT security_stamp FROM identity.users WHERE id = '{account.Id}'"));
                secrets.Add(db.Single($"SELECT password_hash FROM identity.users WHERE id = '{account.Id}'"));

                // S1.4c: an account token is issued, emailed (captured, not sent) and consumed.
                await using (var scope = factory.Services.CreateAsyncScope())
                {
                    var store = scope.ServiceProvider.GetRequiredService<IAccountTokenStore>();
                    var transactions = scope.ServiceProvider.GetRequiredService<ITransactionRunner>();
                    var issued = await transactions.ExecuteWithOutcomeAsync(async ct =>
                        TransactionOutcome<IssuedAccountToken>.Commit(await store.IssueAsync(account.Id, AccountTokenPurpose.PasswordReset, ct)));
                    secrets.Add(issued.Value);
                    await scope.ServiceProvider.GetRequiredService<IAccountEmails>()
                        .SendPasswordResetAsync(new AccountEmailRecipient(account.Email, "Log Test", "en"), issued.Value, issued.ExpiresAt);
                    Assert.Equal(account.Id, await transactions.ExecuteWithOutcomeAsync(async ct =>
                        TransactionOutcome<Guid?>.Commit(await store.ConsumeAsync(issued.Value, AccountTokenPurpose.PasswordReset, ct))));
                }

                var email = factory.Emails.SingleTo(account.Email);
                Assert.Contains("#token=", email.TextBody, StringComparison.Ordinal); // the link exists, only in the email
                secrets.Add("#token=");
                secrets.Add(account.Email); // recipients are masked in logs

                // S1.4d: forgot-password and reset-password over HTTP, including a rejected new password.
                const string newPassword = "log-test-new-password";
                const string rejectedPassword = "short-pw1";
                secrets.Add(newPassword);
                secrets.Add(rejectedPassword);
                Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest(account.Email))).StatusCode);
                var resetEmail = factory.Emails.To(account.Email)[^1];
                var resetToken = System.Text.RegularExpressions.Regex.Match(resetEmail.TextBody, "#token=([A-Za-z0-9_-]{43})").Groups[1].Value;
                Assert.Equal(43, resetToken.Length);
                secrets.Add(resetToken);
                secrets.Add(resetEmail.TextBody.Split('\n').Single(line => line.Contains("#token=", StringComparison.Ordinal)).Trim()); // the whole link
                Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/reset-password", new ResetPasswordRequest(resetToken, rejectedPassword))).StatusCode);
                Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/reset-password", new ResetPasswordRequest(resetToken, newPassword))).StatusCode);
                Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/reset-password", new ResetPasswordRequest(resetToken, newPassword))).StatusCode);
                secrets.Add(db.Single($"SELECT security_stamp FROM identity.users WHERE id = '{account.Id}'"));
                secrets.Add(db.Single($"SELECT password_hash FROM identity.users WHERE id = '{account.Id}'"));

                // S1.4e: a SuperAdmin invites an AcademicAdmin, resends, and the invitee accepts.
                const string inviteePassword = "log-test-invitee-password";
                secrets.Add(inviteePassword);
                var admin = await TestSessions.CreateAsync(factory);
                var inviteeEmail = $"log-invitee-{Guid.NewGuid():N}@example.com";
                secrets.Add(inviteeEmail);
                using (var invite = new HttpRequestMessage(HttpMethod.Post, "/api/v1/users/invitations")
                {
                    Content = JsonContent.Create(new CreateInvitationRequest(inviteeEmail, "Log Invitee", "en", InvitationTypes.AcademicAdmin)),
                })
                {
                    invite.Headers.Add("Cookie", admin.Cookie);
                    using var created = await client.SendAsync(invite);
                    Assert.Equal(HttpStatusCode.Created, created.StatusCode);
                    var inviteeId = (await created.Content.ReadFromJsonAsync<InvitationResponse>(InvitationTests.JsonOptions))!.UserId;
                    using var resend = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/users/{inviteeId}/invitations/resend");
                    resend.Headers.Add("Cookie", admin.Cookie);
                    Assert.Equal(HttpStatusCode.Accepted, (await client.SendAsync(resend)).StatusCode);
                }

                foreach (var invitation in factory.Emails.To(inviteeEmail))
                {
                    var invitationToken = System.Text.RegularExpressions.Regex.Match(invitation.TextBody, "#token=([A-Za-z0-9_-]{43})").Groups[1].Value;
                    Assert.Equal(43, invitationToken.Length);
                    secrets.Add(invitationToken);
                    secrets.Add(invitation.TextBody.Split((char)10).Single(line => line.Contains("#token=", StringComparison.Ordinal)).Trim());
                }

                var acceptToken = secrets[^1].Split("#token=")[1];
                Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/accept-invitation", new AcceptInvitationRequest(acceptToken, rejectedPassword))).StatusCode);
                Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/accept-invitation", new AcceptInvitationRequest(acceptToken, inviteePassword))).StatusCode);
                Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/auth/accept-invitation", new AcceptInvitationRequest(acceptToken, inviteePassword))).StatusCode);

                // S1.5a: the user list searched by the invitee's address (a query-string value), and the detail.
                using (var list = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/users?search={Uri.EscapeDataString(inviteeEmail)}"))
                {
                    list.Headers.Add("Cookie", admin.Cookie);
                    using var listed = await client.SendAsync(list);
                    Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
                    Assert.Contains(inviteeEmail, await listed.Content.ReadAsStringAsync(), StringComparison.Ordinal);
                }

                const string nameSearch = "Log Invitee";
                using (var byName = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/users?search={Uri.EscapeDataString(nameSearch)}&sort=-lastLoginAt"))
                {
                    byName.Headers.Add("Cookie", admin.Cookie);
                    Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(byName)).StatusCode);
                }

                secrets.Add(Uri.EscapeDataString(inviteeEmail)); // the encoded form as it travels in the URL

                // S1.6c: the invitee changes the password (a wrong attempt first); the new cookies are secrets too.
                const string changedPassword = "log-test-changed-password";
                secrets.Add(changedPassword);
                using (var inviteeClient = factory.CreateBrowserClient())
                {
                    using var signIn = await TestAccounts.LoginAsync(inviteeClient, inviteeEmail, inviteePassword);
                    Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);
                    var inviteeAccess = TestAccounts.CookiePair(signIn, AuthCookieNames.AccessToken)!;
                    secrets.Add(inviteeAccess.Split('=', 2)[1]);
                    secrets.Add(TestAccounts.CookiePair(signIn, AuthCookieNames.RefreshToken)!.Split('=', 2)[1]);
                    foreach (var (current, next, expected) in new[]
                    {
                        ("wrong-current-password", changedPassword, HttpStatusCode.BadRequest),
                        (inviteePassword, changedPassword, HttpStatusCode.NoContent),
                    })
                    {
                        using var change = new HttpRequestMessage(HttpMethod.Put, "/api/v1/me/password") { Content = JsonContent.Create(new ChangePasswordRequest(current, next)) };
                        change.Headers.Add("Cookie", inviteeAccess);
                        using var changed = await inviteeClient.SendAsync(change);
                        Assert.Equal(expected, changed.StatusCode);
                        if (changed.StatusCode == HttpStatusCode.NoContent)
                        {
                            secrets.Add(TestAccounts.CookiePair(changed, AuthCookieNames.AccessToken)!.Split('=', 2)[1]);
                            secrets.Add(TestAccounts.CookiePair(changed, AuthCookieNames.RefreshToken)!.Split('=', 2)[1]);
                        }
                    }
                }

                secrets.Add("wrong-current-password");

                // S2.5: a SuperAdmin enrolls, signs in with a code and with a recovery code, and regenerates the codes.
                var superAdmin = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
                using (var adminClient = factory.CreateBrowserClient())
                {
                    var step = await TestAccounts.LoginAsync(adminClient, superAdmin.Email, TestAccounts.Password);
                    secrets.Add(TestTwoFactor.Challenge(step)!.Split('=', 2)[1]);
                    var setup = await TestTwoFactor.PostAsync(adminClient, TestTwoFactor.SetupPath, null, TestTwoFactor.Challenge(step));
                    var secret = (await setup.Content.ReadFromJsonAsync<TwoFactorSetupResponse>())!;
                    secrets.Add(secret.Secret);
                    secrets.Add(secret.OtpAuthUri);
                    secrets.Add(TestTwoFactor.Challenge(setup)!.Split('=', 2)[1]);
                    secrets.Add(db.Single($"SELECT pending_secret FROM identity.two_factor_challenges WHERE user_id = '{superAdmin.Id}' AND consumed_at IS NULL"));
                    var wrong = await TestTwoFactor.PostAsync(adminClient, TestTwoFactor.EnablePath, new TwoFactorEnableRequest("000000"), TestTwoFactor.Challenge(setup));
                    var enable = await TestTwoFactor.PostAsync(
                        adminClient, TestTwoFactor.EnablePath, new TwoFactorEnableRequest(TestTwoFactor.CodeAt(secret.Secret, factory.Clock.GetUtcNow())), TestTwoFactor.Challenge(wrong) ?? TestTwoFactor.Challenge(setup));
                    Assert.Equal(HttpStatusCode.OK, enable.StatusCode);
                    var codes = (await enable.Content.ReadFromJsonAsync<RecoveryCodesResponse>())!.RecoveryCodes;
                    secrets.AddRange(codes);
                    secrets.AddRange(codes.Select(code => code.Replace("-", "", StringComparison.Ordinal)));
                    secrets.Add(db.Single($"SELECT value FROM identity.user_tokens WHERE user_id = '{superAdmin.Id}'"));

                    var signedIn = await TestTwoFactor.SignInAsync(adminClient, factory, superAdmin.Email, secret.Secret);
                    Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
                    var adminAccess = TestAccounts.CookiePair(signedIn, AuthCookieNames.AccessToken)!;
                    secrets.Add(adminAccess.Split('=', 2)[1]);

                    var recoveryStep = await TestAccounts.LoginAsync(adminClient, superAdmin.Email, TestAccounts.Password);
                    secrets.Add(TestTwoFactor.Challenge(recoveryStep)!.Split('=', 2)[1]);
                    var recovered = await TestTwoFactor.PostAsync(adminClient, TestTwoFactor.VerifyPath, new TwoFactorVerifyRequest(null, codes[0]), TestTwoFactor.Challenge(recoveryStep));
                    Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
                    var recoveredAccess = TestAccounts.CookiePair(recovered, AuthCookieNames.AccessToken)!;
                    secrets.Add(recoveredAccess.Split('=', 2)[1]);

                    factory.Clock.Advance(TimeSpan.FromSeconds(30));
                    var regenerated = await TestTwoFactor.PostAsync(
                        adminClient, TestTwoFactor.RecoveryCodesPath,
                        new RegenerateRecoveryCodesRequest(TestAccounts.Password, TestTwoFactor.CodeAt(secret.Secret, factory.Clock.GetUtcNow())), recoveredAccess);
                    Assert.Equal(HttpStatusCode.OK, regenerated.StatusCode);
                    secrets.AddRange((await regenerated.Content.ReadFromJsonAsync<RecoveryCodesResponse>())!.RecoveryCodes);
                }
            }
            finally
            {
                factory.Clock.Reset();
                await ((IAsyncLifetime)factory).DisposeAsync();
            }
        }
        finally
        {
            Console.SetOut(originalOut);
            foreach (var name in logging.Keys)
            {
                Environment.SetEnvironmentVariable(name, null);
            }
        }

        var logs = captured.ToString();
        Assert.Contains("/api/v1/auth/login", logs, StringComparison.Ordinal); // the capture really saw the requests
        Assert.Contains("/api/v1/auth/reset-password", logs, StringComparison.Ordinal);
        Assert.Contains("/api/v1/auth/accept-invitation", logs, StringComparison.Ordinal);
        Assert.Contains("/api/v1/users/invitations", logs, StringComparison.Ordinal);
        Assert.Contains("identity.account_tokens", logs, StringComparison.Ordinal);
        Assert.Contains("identity.sessions", logs, StringComparison.Ordinal); // ...including EF's SQL logging
        Assert.Contains("/api/v1/auth/2fa/verify", logs, StringComparison.Ordinal);
        Assert.Contains("identity.two_factor_challenges", logs, StringComparison.Ordinal);
        Assert.All(secrets, secret => Assert.DoesNotContain(secret, logs, StringComparison.Ordinal));
    }

    /// <summary>
    /// G1 Email Outbox, S1: enqueueing an account-token email and opening its payload write neither the token, its
    /// protected payload nor the recipient's address to the logs (every log event, including EF's SQL, captured).
    /// </summary>
    [Fact]
    public async Task OutboxEnqueue_LeaksNoTokenPayloadOrAddressIntoTheLogs()
    {
        var originalOut = Console.Out;
        var captured = new StringWriter();
        var logging = new Dictionary<string, string>
        {
            ["Serilog__WriteTo__0__Name"] = "Console",
            ["Serilog__MinimumLevel__Default"] = "Verbose",
            ["Serilog__MinimumLevel__Override__Microsoft"] = "Debug",
            ["Serilog__MinimumLevel__Override__Microsoft.EntityFrameworkCore.Database.Command"] = "Information",
            ["Serilog__MinimumLevel__Override__System"] = "Debug",
        };
        Console.SetOut(TextWriter.Synchronized(captured));
        foreach (var (name, value) in logging)
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        var secrets = new List<string>();
        int before;
        try
        {
            var factory = new LogCaptureApiFactory();
            await ((IAsyncLifetime)factory).InitializeAsync();
            try
            {
                var account = await TestAccounts.CreateAsync(factory, SystemRoles.AcademicAdmin);
                var token = System.Buffers.Text.Base64Url.EncodeToString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
                secrets.Add(token);
                secrets.Add(account.Email);
                before = captured.ToString().Length; // only what the outbox itself logs is examined

                await using var scope = factory.Services.CreateAsyncScope();
                var outbox = scope.ServiceProvider.GetRequiredService<Application.Notification.INotificationOutbox>();
                await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(ct => outbox.EnqueueAccountTokenEmailAsync(
                    new Application.Notification.AccountTokenEmail(Domain.Notification.OutboxMessageKind.PasswordReset, account.Id, token, factory.Clock.GetUtcNow().AddHours(1)), ct));

                var payload = Convert.FromHexString(new TestDatabase(factory.PostgresConnectionString).Single(
                    $"SELECT encode(protected_payload, 'hex') FROM notification.outbox_messages WHERE recipient_user_id = '{account.Id}'"));
                secrets.Add(Convert.ToHexString(payload));
                secrets.Add(Convert.ToHexString(payload).ToLowerInvariant());
                secrets.Add(Convert.ToBase64String(payload));
                var opened = scope.ServiceProvider.GetRequiredService<Application.Notification.IAccountTokenPayloadProtector>()
                    .Unprotect(Domain.Notification.OutboxMessageKind.PasswordReset, account.Id, payload);
                Assert.IsType<Application.Notification.TokenPayloadResult.Valid>(opened);
            }
            finally
            {
                await ((IAsyncLifetime)factory).DisposeAsync();
            }
        }
        finally
        {
            Console.SetOut(originalOut);
            foreach (var name in logging.Keys)
            {
                Environment.SetEnvironmentVariable(name, null);
            }
        }

        var logs = captured.ToString()[before..];
        Assert.Contains("notification.outbox_messages", logs, StringComparison.Ordinal); // the capture really saw the outbox SQL
        Assert.Contains("identity.users", logs, StringComparison.Ordinal);
        Assert.All(secrets, secret => Assert.DoesNotContain(secret, logs, StringComparison.Ordinal));
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path, string cookies)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add("Cookie", cookies);
        return await client.SendAsync(request);
    }
}

/// <summary>Tests that redirect <see cref="Console.Out"/> never run in parallel with each other.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ConsoleCapture
{
    public const string Name = "Console capture";
}
