using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text;
using LearningPlatform.API.Common.Commands;
using LearningPlatform.Application.Common.Privacy;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Own disposable database for the break-glass tests.</summary>
public sealed class BreakGlassApiFactory : AuthApiFactory;

/// <summary>
/// S2.5-11: the local break-glass command <c>reset-superadmin-2fa</c>. It must be explicitly confirmed, act only on an
/// enrolled SuperAdmin, reset everything 2FA-related in one transaction, end every session, audit the reset, and run
/// as a command mode without ever starting the web server. It is tested before any real enrollment (S2.5-11).
/// </summary>
public sealed class BreakGlassTests(BreakGlassApiFactory factory) : IClassFixture<BreakGlassApiFactory>
{
    [Fact]
    public async Task Refuses_WithoutExactConfirmation_ForUnknownOrOtherAccounts_AndWithout2Fa_ChangingNothing()
    {
        var superAdmin = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrolled = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        await TestTwoFactor.EnrollAsync(factory, enrolled.Id);
        var academic = await TestAccounts.CreateAsync(factory, SystemRoles.AcademicAdmin);
        var before = State(enrolled.Id);

        Assert.Equal(ResetSuperAdminTwoFactorCli.ExitCodes.InvalidInput, (await RunAsync("--email", enrolled.Email)).ExitCode);
        Assert.Equal(ResetSuperAdminTwoFactorCli.ExitCodes.InvalidInput, (await RunAsync("--email", enrolled.Email, "--confirm", "yes")).ExitCode);
        Assert.Equal(ResetSuperAdminTwoFactorCli.ExitCodes.InvalidInput, (await RunAsync("--email", enrolled.Email, "--confirm", enrolled.Email.ToUpperInvariant())).ExitCode);
        Assert.Equal(ResetSuperAdminTwoFactorCli.ExitCodes.InvalidInput, (await RunAsync()).ExitCode);
        Assert.Equal(ResetSuperAdminTwoFactorCli.ExitCodes.AccountNotFound, (await RunAsync("--email", "nobody@example.com", "--confirm", "nobody@example.com")).ExitCode);
        Assert.Equal(ResetSuperAdminTwoFactorCli.ExitCodes.AccountNotFound, (await RunAsync("--email", academic.Email, "--confirm", academic.Email)).ExitCode);
        Assert.Equal(ResetSuperAdminTwoFactorCli.ExitCodes.NotEnrolled, (await RunAsync($"--email={superAdmin.Email}", $"--confirm={superAdmin.Email}")).ExitCode);

        Assert.Equal(before, State(enrolled.Id));
        Assert.Equal("0", Scalar($"SELECT count(*) FROM audit.audit_logs WHERE action = 'identity.superadmin_two_factor_reset' AND entity_id IN ('{superAdmin.Id}', '{enrolled.Id}', '{academic.Id}')"));
    }

    [Fact]
    public async Task Reset_DisablesEverything2Fa_EndsEverySessionAndChallenge_AuditsIt_AndForcesEnrollmentAgain()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrolled = await TestTwoFactor.EnrollAsync(factory, account.Id);
        var session = await TestSessions.AddSessionAsync(factory, account.Id, SystemRoles.SuperAdmin);
        using var client = factory.CreateBrowserClient();
        var pending = TestTwoFactor.Challenge(await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password));
        var stampBefore = Scalar($"SELECT security_stamp FROM identity.users WHERE id = '{account.Id}'");

        var (exitCode, output) = await RunAsync("--email", account.Email, "--confirm", account.Email);

        Assert.Equal(ResetSuperAdminTwoFactorCli.ExitCodes.Success, exitCode);
        Assert.Contains(EmailMask.Mask(account.Email), output, StringComparison.Ordinal);
        Assert.DoesNotContain(account.Email, output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(enrolled.Secret, output, StringComparison.Ordinal);

        Assert.Equal("f|", Scalar($"SELECT two_factor_enabled::text::char || '|' || coalesce(two_factor_last_time_step::text, '') FROM identity.users WHERE id = '{account.Id}'"));
        Assert.NotEqual(stampBefore, Scalar($"SELECT security_stamp FROM identity.users WHERE id = '{account.Id}'"));
        Assert.Equal("0", Scalar($"SELECT count(*) FROM identity.user_tokens WHERE user_id = '{account.Id}'"));
        Assert.Equal("0", Scalar($"SELECT count(*) FROM identity.recovery_codes WHERE user_id = '{account.Id}'"));
        Assert.Equal("0", Scalar($"SELECT count(*) FROM identity.two_factor_challenges WHERE user_id = '{account.Id}' AND consumed_at IS NULL"));
        Assert.Equal("two_factor_reset", Scalar($"SELECT revoked_reason FROM identity.sessions WHERE id = '{session.SessionId}'"));
        Assert.Equal(
            "Success|break_glass_cli|1|10|",
            Scalar($"SELECT outcome || '|' || (metadata->>'source') || '|' || (metadata->>'revokedSessions') || '|' || (metadata->>'codesRemoved') || '|' || coalesce(actor_user_id::text, '') FROM audit.audit_logs WHERE entity_id = '{account.Id}' AND action = 'identity.superadmin_two_factor_reset'"));

        // The old session and challenge no longer work; the next sign-in must enroll again (S2.5-2).
        Assert.Equal("auth.two_factor_challenge_invalid", await CodeOf(await TestTwoFactor.PostAsync(client, TestTwoFactor.VerifyPath, new LearningPlatform.Contracts.Identity.TwoFactorVerifyRequest(TestTwoFactor.CodeAt(enrolled.Secret, factory.Clock.GetUtcNow()), null), pending)));
        var login = await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);
        Assert.Equal(HttpStatusCode.Accepted, login.StatusCode);
        Assert.Contains("\"step\":\"setup\"", await login.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_RunsAsALocalProcess_WithoutTheWebServer_AndAuditsItsUserAgent()
    {
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.SuperAdmin);
        var enrolled = await TestTwoFactor.EnrollAsync(factory, account.Id);

        var (exitCode, output) = await RunProcessAsync("--email", account.Email, "--confirm", account.Email);

        Assert.True(exitCode == ResetSuperAdminTwoFactorCli.ExitCodes.Success, output);
        Assert.DoesNotContain("Now listening", output, StringComparison.Ordinal);
        Assert.DoesNotContain(account.Email, output, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(enrolled.Secret, output, StringComparison.Ordinal);
        Assert.Equal("f", Scalar($"SELECT two_factor_enabled::text::char FROM identity.users WHERE id = '{account.Id}'"));
        Assert.Equal(
            "LearningPlatform.API reset-superadmin-2fa",
            Scalar($"SELECT user_agent FROM audit.audit_logs WHERE entity_id = '{account.Id}' AND action = 'identity.superadmin_two_factor_reset'"));
    }

    private async Task<(int ExitCode, string Output)> RunAsync(params string[] arguments)
    {
        var logger = new CapturingLogger();
        var exitCode = await ResetSuperAdminTwoFactorCli.RunAsync(factory.Services, [ResetSuperAdminTwoFactorCli.CommandName, .. arguments], logger);
        return (exitCode, logger.Text);
    }

    /// <summary><c>dotnet LearningPlatform.API.dll reset-superadmin-2fa …</c> as a real child process (Testing environment).</summary>
    private async Task<(int ExitCode, string Output)> RunProcessAsync(params string[] arguments)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "LearningPlatform.API.dll"));
        start.ArgumentList.Add(ResetSuperAdminTwoFactorCli.CommandName);
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Testing";
        start.Environment["DOTNET_ENVIRONMENT"] = "Testing";
        start.Environment["Serilog__WriteTo__0__Name"] = "Console";
        start.Environment["ConnectionStrings__Postgres"] = factory.PostgresConnectionString;
        start.Environment["ConnectionStrings__Redis"] = ApiFactory.UnreachableRedis;
        start.Environment["DataProtection__Certificate__Path"] = TestCertificates.Shared.Path;
        start.Environment["DataProtection__Certificate__Password"] = TestCertificates.Shared.Password;

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("The break-glass command did not exit; it must never start the web server.");
        }

        return (process.ExitCode, await stdout + await stderr);
    }

    private static async Task<string?> CodeOf(HttpResponseMessage response)
    {
        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    /// <summary>Everything the reset could change, for "nothing changed" comparisons.</summary>
    private string State(Guid userId) =>
        Scalar($"SELECT u.two_factor_enabled::text || u.security_stamp || coalesce(u.two_factor_last_time_step::text, '') || (SELECT count(*) FROM identity.recovery_codes r WHERE r.user_id = u.id) || (SELECT count(*) FROM identity.user_tokens t WHERE t.user_id = u.id) FROM identity.users u WHERE u.id = '{userId}'")!;

    private string? Scalar(string sql)
    {
        using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        connection.Open();
        using var command = new NpgsqlCommand(sql, connection);
        var value = command.ExecuteScalar();
        return value is null or DBNull ? null : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
    }

    private sealed class CapturingLogger : ILogger
    {
        private readonly ConcurrentQueue<string> _lines = new();

        public string Text => string.Join(Environment.NewLine, _lines);

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var builder = new StringBuilder(formatter(state, exception));
            if (exception is not null)
            {
                builder.Append(' ').Append(exception);
            }

            _lines.Enqueue(builder.ToString());
        }
    }
}
