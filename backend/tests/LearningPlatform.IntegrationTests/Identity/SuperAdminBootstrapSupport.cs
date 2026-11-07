using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using LearningPlatform.API.Common.Commands;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LearningPlatform.IntegrationTests.Identity;

/// <summary>Own containers: each bootstrap test class needs a database without a SuperAdmin.</summary>
public sealed class BootstrapProcessApiFactory : ContainersApiFactory;

public sealed class BootstrapValidationApiFactory : ContainersApiFactory;

public sealed class BootstrapConcurrencyApiFactory : ContainersApiFactory;

/// <summary>Helpers shared by the SuperAdmin bootstrap tests.</summary>
internal static class SuperAdminBootstrapSupport
{
    /// <summary>A random password of the required length, unique per test run.</summary>
    public static string NewPassword() => "bootstrap-test-" + Guid.NewGuid().ToString("N");

    public static string NewEmail() => $"root-{Guid.NewGuid():N}@example.com";

    public static IConfiguration Configuration(string? email, string? fullName, string? password, string? language = null)
    {
        var values = new Dictionary<string, string?>();
        AddIfPresent(values, "Email", email);
        AddIfPresent(values, "FullName", fullName);
        AddIfPresent(values, "Password", password);
        AddIfPresent(values, "PreferredLanguage", language);
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    /// <summary>Runs the command in process, against the factory's services, capturing its log output.</summary>
    public static async Task<(int ExitCode, string Log)> RunInProcessAsync(ContainersApiFactory factory, IConfiguration configuration)
    {
        var logger = new CapturingLogger();
        var exitCode = await BootstrapSuperAdminCli.RunAsync(factory.Services, configuration, logger);
        return (exitCode, logger.Text);
    }

    /// <summary>
    /// Runs <c>dotnet LearningPlatform.API.dll bootstrap-superadmin</c> as a real child process in the
    /// Testing environment against the factory's PostgreSQL container, with the bootstrap values in
    /// <c>Bootstrap__SuperAdmin__*</c> environment variables. Returns the exit code and all output.
    /// </summary>
    public static async Task<(int ExitCode, string Output)> RunProcessAsync(
        ContainersApiFactory factory,
        string email,
        string fullName,
        string password,
        string? language)
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "LearningPlatform.API.dll"));
        start.ArgumentList.Add(BootstrapSuperAdminCli.CommandName);
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Testing";
        start.Environment["DOTNET_ENVIRONMENT"] = "Testing";
        // The console sink is configured per environment (Development, Production); add it for Testing
        // so the test sees exactly what an operator would see.
        start.Environment["Serilog__WriteTo__0__Name"] = "Console";
        // The bootstrap command mode must work without any JWT settings (S1.3): make sure none are inherited.
        foreach (var variable in start.Environment.Keys.Where(key => key.StartsWith("Jwt__", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(variable);
        }
        start.Environment["ConnectionStrings__Postgres"] = factory.PostgresConnectionString;
        start.Environment["ConnectionStrings__Redis"] = ApiFactory.UnreachableRedis;
        start.Environment["DataProtection__Certificate__Path"] = TestCertificates.Shared.Path;
        start.Environment["DataProtection__Certificate__Password"] = TestCertificates.Shared.Password;
        start.Environment["Bootstrap__SuperAdmin__Email"] = email;
        start.Environment["Bootstrap__SuperAdmin__FullName"] = fullName;
        start.Environment["Bootstrap__SuperAdmin__Password"] = password;
        if (language is not null)
        {
            start.Environment["Bootstrap__SuperAdmin__PreferredLanguage"] = language;
        }

        using var process = Process.Start(start)!;
        var output = new StringBuilder();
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
            throw new TimeoutException("The bootstrap command did not exit; it must never start the web server.");
        }

        output.Append(await stdout).Append(await stderr);
        return (process.ExitCode, output.ToString());
    }

    public static async Task<int> SuperAdminCountAsync(ContainersApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users
            .IgnoreQueryFilters()
            .CountAsync(user => user.RoleId == SystemRoles.SuperAdminId);
    }

    public static async Task<List<AuditLog>> BootstrapAuditRowsAsync(ContainersApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<AuditLog>()
            .AsNoTracking()
            .Where(row => row.Action.StartsWith("identity.superadmin_bootstrap"))
            .OrderBy(row => row.Id)
            .ToListAsync();
    }

    /// <summary>The stored text of audit rows, for "the password is not there" checks.</summary>
    public static string StoredText(IEnumerable<AuditLog> rows) =>
        string.Join('\n', rows.Select(row => string.Join('|', row.Action, row.EntityId, row.UserAgent, row.CorrelationId, row.Changes, row.Metadata)));

    private static void AddIfPresent(Dictionary<string, string?> values, string key, string? value)
    {
        if (value is not null)
        {
            values[$"{BootstrapSuperAdminCli.ConfigurationSection}:{key}"] = value;
        }
    }

    private sealed class CapturingLogger : ILogger
    {
        private readonly ConcurrentQueue<string> _lines = new();

        public string Text => string.Join('\n', _lines);

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            _lines.Enqueue($"{logLevel}: {formatter(state, exception)} {exception}");
    }
}
