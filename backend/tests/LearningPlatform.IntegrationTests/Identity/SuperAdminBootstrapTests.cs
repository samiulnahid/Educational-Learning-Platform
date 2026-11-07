using LearningPlatform.API.Common.Commands;
using LearningPlatform.Application.Identity;
using LearningPlatform.Application.Identity.Bootstrap.BootstrapSuperAdmin;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using static LearningPlatform.IntegrationTests.Identity.SuperAdminBootstrapSupport;

namespace LearningPlatform.IntegrationTests.Identity;

/// <summary>
/// The real command: <c>dotnet LearningPlatform.API.dll bootstrap-superadmin</c> as a child process
/// against a disposable PostgreSQL container (never the developer's database).
/// </summary>
public sealed class SuperAdminBootstrapTests(BootstrapProcessApiFactory factory) : IClassFixture<BootstrapProcessApiFactory>
{
    [Fact]
    public async Task Command_FirstRunCreatesTheSuperAdmin_SecondRunIsRefused()
    {
        var email = NewEmail();
        var password = NewPassword();

        var (exitCode, output) = await RunProcessAsync(factory, email, "Root Admin", password, "bn");

        Assert.True(exitCode == BootstrapSuperAdminCli.ExitCodes.Success, output);
        Assert.DoesNotContain(password, output, StringComparison.Ordinal);
        Assert.DoesNotContain(email, output, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(EmailMaskOf(email), output, StringComparison.Ordinal);
        Assert.Contains("Remove Bootstrap:SuperAdmin:Password", output, StringComparison.Ordinal);
        Assert.DoesNotContain("Now listening", output, StringComparison.Ordinal);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByEmailAsync(email);
            Assert.NotNull(user);
            Assert.Equal(SystemRoles.SuperAdminId, user.RoleId);
            Assert.Equal(AccountStatus.Active, user.Status);
            Assert.True(user.EmailConfirmed);
            Assert.Equal("bn", user.PreferredLanguageCode);
            Assert.NotEqual(password, user.PasswordHash);
            Assert.True(await userManager.CheckPasswordAsync(user, password));

            var success = Assert.Single(await BootstrapAuditRowsAsync(factory));
            Assert.Equal(BootstrapSuperAdminHandler.SucceededAction, success.Action);
            Assert.Equal(AuditOutcome.Success, success.Outcome);
            Assert.Equal(user.Id.ToString(), success.EntityId);
            Assert.Equal("LearningPlatform.API bootstrap-superadmin", success.UserAgent);
            Assert.False(string.IsNullOrEmpty(success.CorrelationId));
            Assert.Null(success.IpAddress);
            Assert.Contains(email, success.Changes, StringComparison.Ordinal); // the identifier, in the audit record only
        }

        var (secondExitCode, secondOutput) = await RunProcessAsync(factory, NewEmail(), "Second Root", password, null);

        Assert.True(secondExitCode == BootstrapSuperAdminCli.ExitCodes.SuperAdminExists, secondOutput);
        Assert.DoesNotContain(password, secondOutput, StringComparison.Ordinal);
        Assert.Equal(1, await SuperAdminCountAsync(factory));

        var rows = await BootstrapAuditRowsAsync(factory);
        Assert.Equal(2, rows.Count);
        var refused = rows[1];
        Assert.Equal((BootstrapSuperAdminHandler.RefusedAction, AuditOutcome.Failure), (refused.Action, refused.Outcome));
        Assert.Contains(IdentityErrorCodes.SuperAdminExists, refused.Metadata, StringComparison.Ordinal);
        Assert.DoesNotContain(password, StoredText(rows), StringComparison.Ordinal);
    }

    private static string EmailMaskOf(string email) => LearningPlatform.Application.Common.Privacy.EmailMask.Mask(email);
}

/// <summary>Invalid configuration never creates a user; a normal host start never bootstraps.</summary>
public sealed class SuperAdminBootstrapValidationTests(BootstrapValidationApiFactory factory) : IClassFixture<BootstrapValidationApiFactory>
{
    [Fact]
    public async Task NormalHostStart_WithBootstrapConfiguration_CreatesNoUser()
    {
        await using var app = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Bootstrap:SuperAdmin:Email", NewEmail());
            builder.UseSetting("Bootstrap:SuperAdmin:FullName", "Never Created");
            builder.UseSetting("Bootstrap:SuperAdmin:Password", NewPassword());
        });
        using var client = app.CreateClient();

        Assert.True((await client.GetAsync("/health/live")).IsSuccessStatusCode);
        Assert.Equal(0, await SuperAdminCountAsync(factory));
    }

    [Fact]
    public async Task Command_MissingConfiguration_ExitsWithInvalidInputAndWritesNothing()
    {
        var auditBefore = (await BootstrapAuditRowsAsync(factory)).Count;

        var (exitCode, log) = await RunInProcessAsync(factory, Configuration(null, null, null));

        Assert.Equal(BootstrapSuperAdminCli.ExitCodes.InvalidInput, exitCode);
        Assert.Contains(IdentityErrorCodes.BootstrapInvalidConfiguration, log, StringComparison.Ordinal);
        Assert.Equal(auditBefore, (await BootstrapAuditRowsAsync(factory)).Count);
        Assert.Equal(0, await SuperAdminCountAsync(factory));
    }

    [Fact]
    public async Task Command_UnsupportedLanguage_ExitsWithInvalidInputAndWritesNothing()
    {
        var password = NewPassword();
        var auditBefore = (await BootstrapAuditRowsAsync(factory)).Count;

        var (exitCode, log) = await RunInProcessAsync(factory, Configuration(NewEmail(), "Root", password, "fr"));

        Assert.Equal(BootstrapSuperAdminCli.ExitCodes.InvalidInput, exitCode);
        Assert.DoesNotContain(password, log, StringComparison.Ordinal);
        Assert.Equal(auditBefore, (await BootstrapAuditRowsAsync(factory)).Count);
        Assert.Equal(0, await SuperAdminCountAsync(factory));
    }

    [Fact]
    public async Task Command_WeakPassword_ExitsWithInvalidInputAndCommitsOnlyTheFailureEvent()
    {
        const string weakPassword = "short-pw1"; // 9 characters
        var email = NewEmail();
        var auditBefore = (await BootstrapAuditRowsAsync(factory)).Count;

        var (exitCode, log) = await RunInProcessAsync(factory, Configuration(email, "Root", weakPassword));

        Assert.Equal(BootstrapSuperAdminCli.ExitCodes.InvalidInput, exitCode);
        Assert.Contains(IdentityErrorCodes.AccountInvalid, log, StringComparison.Ordinal);
        Assert.DoesNotContain(weakPassword, log, StringComparison.Ordinal);
        Assert.DoesNotContain(email, log, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, await SuperAdminCountAsync(factory));

        var rows = await BootstrapAuditRowsAsync(factory);
        Assert.Equal(auditBefore + 1, rows.Count);
        var refused = rows[^1];
        Assert.Equal((BootstrapSuperAdminHandler.RefusedAction, AuditOutcome.Failure), (refused.Action, refused.Outcome));
        Assert.Contains(IdentityErrorCodes.AccountInvalid, refused.Metadata, StringComparison.Ordinal);
        Assert.DoesNotContain(weakPassword, StoredText(rows), StringComparison.Ordinal);
    }
}

/// <summary>Concurrent runs are serialized by the row lock: exactly one SuperAdmin is created.</summary>
public sealed class SuperAdminBootstrapConcurrencyTests(BootstrapConcurrencyApiFactory factory) : IClassFixture<BootstrapConcurrencyApiFactory>
{
    [Fact]
    public async Task Command_ParallelRuns_CreateExactlyOneSuperAdmin()
    {
        const int runs = 6;
        var password = NewPassword();

        var results = await Task.WhenAll(Enumerable.Range(0, runs).Select(_ =>
            Task.Run(() => RunInProcessAsync(factory, Configuration(NewEmail(), "Parallel Root", password)))));

        Assert.Single(results, result => result.ExitCode == BootstrapSuperAdminCli.ExitCodes.Success);
        Assert.Equal(runs - 1, results.Count(result => result.ExitCode == BootstrapSuperAdminCli.ExitCodes.SuperAdminExists));
        Assert.Equal(1, await SuperAdminCountAsync(factory));

        var rows = await BootstrapAuditRowsAsync(factory);
        Assert.Single(rows, row => row.Outcome == AuditOutcome.Success);
        Assert.Equal(runs - 1, rows.Count(row => row.Outcome == AuditOutcome.Failure));
        Assert.All(results, result => Assert.DoesNotContain(password, result.Log, StringComparison.Ordinal));
    }
}

/// <summary>Command-mode detection and its request context, without a database.</summary>
public sealed class BootstrapSuperAdminCliTests
{
    [Theory]
    [InlineData(new[] { "bootstrap-superadmin" }, true)]
    [InlineData(new[] { "bootstrap-superadmin", "--environment", "Development" }, true)]
    [InlineData(new string[0], false)]
    [InlineData(new[] { "Bootstrap-SuperAdmin" }, false)]
    [InlineData(new[] { "--environment", "Development", "bootstrap-superadmin" }, false)]
    [InlineData(new[] { "bootstrap-superadmin-now" }, false)]
    public void IsRequested_OnlyAnExactFirstArgument_EntersCommandMode(string[] args, bool expected)
    {
        Assert.Equal(expected, BootstrapSuperAdminCli.IsRequested(args));
    }

    [Fact]
    public void CreateRequestContext_HasNoIpAFixedUserAgentAndANewCorrelationId()
    {
        var first = BootstrapSuperAdminCli.CreateRequestContext();
        var second = BootstrapSuperAdminCli.CreateRequestContext();

        Assert.Null(first.IpAddress);
        Assert.Equal("LearningPlatform.API bootstrap-superadmin", first.UserAgent);
        Assert.False(string.IsNullOrEmpty(first.CorrelationId));
        Assert.NotEqual(first.CorrelationId, second.CorrelationId);
    }
}
