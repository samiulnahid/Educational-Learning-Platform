using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Notification.Dispatch;
using LearningPlatform.Infrastructure;
using LearningPlatform.Infrastructure.Hosting;
using LearningPlatform.Infrastructure.Notification;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.Infrastructure.Video;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LearningPlatform.IntegrationTests.Platform;

/// <summary>
/// Builds the real Worker host (G1 S4a): <c>Host.CreateApplicationBuilder</c> with the Worker project's own
/// <c>appsettings*.json</c> as content root, then <see cref="WorkerHost.AddLearningPlatformWorker"/>, the exact composition
/// <c>LearningPlatform.Worker/Program.cs</c> calls. Program.cs adds only Serilog and the three system-actor registrations;
/// the tests register equivalent system actors (the Worker assembly is not referenced by this project) and their own
/// logging. Test-only settings (connection strings to disposable containers or unreachable ports, the test certificate)
/// are added last, so no developer setting, database or secret is ever used.
/// </summary>
internal static class TestWorkerHost
{
    private static readonly Lazy<string> WorkerProjectDirectory = new(FindWorkerProjectDirectory);

    /// <param name="appSettingsFile">
    /// An extra <c>appsettings*.json</c> file (outside the repository), loaded after the Worker's own files and before the
    /// test settings, as a deployed appsettings file would be (PR #22 review, Low 1: the video token guard).
    /// </param>
    public static IHost Build(
        string environment,
        IReadOnlyDictionary<string, string?> settings,
        Action<IServiceCollection>? configure = null,
        ILoggerProvider? logs = null,
        string? appSettingsFile = null)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = environment,
            ContentRootPath = WorkerProjectDirectory.Value,
        });

        var values = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = ApiFactory.UnreachablePostgres,
            ["ConnectionStrings:Redis"] = ApiFactory.UnreachableRedis,
            ["DataProtection:Certificate:Path"] = TestCertificates.Shared.Path,
            ["DataProtection:Certificate:Password"] = TestCertificates.Shared.Password,
            ["Frontend:BaseUrl"] = environment == Environments.Development ? "http://localhost:15300" : "https://frontend.test",
        };
        foreach (var (key, value) in settings)
        {
            values[key] = value;
        }

        if (appSettingsFile is not null)
        {
            builder.Configuration.AddJsonFile(appSettingsFile, optional: false, reloadOnChange: false);
        }

        builder.Configuration.AddInMemoryCollection(values);
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Trace);
        if (logs is not null)
        {
            builder.Logging.AddProvider(logs);
        }

        builder.AddLearningPlatformWorker();

        // As Program.cs: background work runs without a user, a client or a profile.
        builder.Services.AddScoped<ICurrentUser, SystemActor>();
        builder.Services.AddSingleton<IRequestContext, SystemActor>();
        builder.Services.AddSingleton<ICurrentUserProfile, SystemActor>();

        configure?.Invoke(builder.Services);
        return builder.Build();
    }

    public static async Task<HealthReport> ReadinessAsync(IHost host) =>
        await host.Services.GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(registration => registration.Tags.Contains(DependencyInjection.ReadyHealthCheckTag));

    private static string FindWorkerProjectDirectory()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "src", "LearningPlatform.Worker");
            if (File.Exists(Path.Combine(candidate, "appsettings.json")))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException("The Worker project directory was not found above the test output.");
    }

    internal sealed class SystemActor : ICurrentUser, IRequestContext, ICurrentUserProfile
    {
        public Guid? UserId => null;

        public Guid? SessionId => null;

        public string? Role => null;

        public bool IsAuthenticated => false;

        public string? IpAddress => null;

        public string? UserAgent => null;

        public string? CorrelationId => null;

        public string? TraceId => Activity.Current?.TraceId.ToString();

        public CurrentUserProfile? Profile => null;
    }
}

/// <summary>Captures every log entry of a host, with its exception text.</summary>
internal sealed class CapturingLogs : ILoggerProvider
{
    public ConcurrentQueue<(string Category, LogLevel Level, string Text)> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Logger(categoryName, Entries);

    public void Dispose()
    {
    }

    private sealed class Logger(string category, ConcurrentQueue<(string, LogLevel, string)> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            entries.Enqueue((category, logLevel, formatter(state, exception) + " " + exception));
    }
}

/// <summary>
/// G1 S4a, no database needed (unreachable ports): the Worker host's fixed settings, provider validation in every
/// environment, startup validation of the S3 settings, and fail-closed, detail-free readiness.
/// </summary>
public sealed class WorkerHostCompositionTests
{
    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public void TheWorkerHost_BuildsWithItsFixedSettings(string environment)
    {
        using var host = TestWorkerHost.Build(environment, new Dictionary<string, string?>());

        Assert.Equal(TimeSpan.FromSeconds(150), host.Services.GetRequiredService<IOptions<HostOptions>>().Value.ShutdownTimeout);
        Assert.False(host.Services.GetRequiredService<IOptions<KeyManagementOptions>>().Value.AutoGenerateKeys);
        Assert.Equal(OutboxDispatchSettings.Default, host.Services.GetRequiredService<OutboxDispatchSettings>());
        Assert.NotNull(host.Services.GetRequiredService<OutboxDispatchCycleRunner>());
        var registrations = host.Services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations;
        Assert.Equal(
            [WorkerReadinessChecks.Postgres, WorkerReadinessChecks.Redis, WorkerReadinessChecks.KeyRing, WorkerReadinessChecks.HangfireSchemaCheck],
            registrations.Select(registration => registration.Name));
        Assert.All(registrations, registration => Assert.Equal([DependencyInjection.ReadyHealthCheckTag], registration.Tags));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public void AConfiguredShutdownTimeout_CannotShortenIt(string environment)
    {
        using var host = TestWorkerHost.Build(environment, new Dictionary<string, string?> { ["shutdownTimeoutSeconds"] = "5" });

        Assert.Equal(WorkerHost.ShutdownTimeout, host.Services.GetRequiredService<IOptions<HostOptions>>().Value.ShutdownTimeout);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public void ConfiguredConcurrentStartOrStop_CannotChangeTheSequentialOrder(string environment)
    {
        // G1 S4b-1, review finding I2: the Hangfire schema gate must finish before the Hangfire server starts.
        using var host = TestWorkerHost.Build(environment, new Dictionary<string, string?>
        {
            ["servicesStartConcurrently"] = "true",
            ["servicesStopConcurrently"] = "true",
        });

        var options = host.Services.GetRequiredService<IOptions<HostOptions>>().Value;
        Assert.False(options.ServicesStartConcurrently);
        Assert.False(options.ServicesStopConcurrently);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public void AScopedServiceCapturedByASingleton_StopsTheBuild_InEveryEnvironment(string environment)
    {
        // Host.CreateApplicationBuilder validates only in Development by default; the Worker validates everywhere.
        var exception = Assert.ThrowsAny<Exception>(() => TestWorkerHost.Build(
            environment, new Dictionary<string, string?>(), services => services.AddSingleton<CaptiveDependency>()));

        Assert.Contains("Cannot consume scoped service", exception.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Development", "RetryBaseDelaySeconds", "59", "RetryBaseDelaySeconds must be between 60 and 3600")]
    [InlineData("Production", "RetryBaseDelaySeconds", "59", "RetryBaseDelaySeconds must be between 60 and 3600")]
    [InlineData("Development", "RetryMaxDelaySeconds", "3601", "RetryMaxDelaySeconds must be between RetryBaseDelaySeconds and 3600")]
    [InlineData("Production", "RetryMaxDelaySeconds", "3601", "RetryMaxDelaySeconds must be between RetryBaseDelaySeconds and 3600")]
    [InlineData("Development", "MaxAttempts", "20", "MaxAttempts")]
    [InlineData("Production", "MaxAttempts", "20", "MaxAttempts")]
    public async Task InvalidDispatchSettings_StopTheWorkerAtStartup(string environment, string key, string value, string expected)
    {
        using var host = TestWorkerHost.Build(
            environment, new Dictionary<string, string?> { [$"{NotificationDispatchOptions.SectionName}:{key}"] = value });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));

        var exception = await Assert.ThrowsAnyAsync<Exception>(() => host.StartAsync(timeout.Token));

        Assert.Contains(expected, exception.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// PR #22 review, Low 1: the Cloudflare Stream token guard runs on the real Worker composition (the configuration
    /// object <c>Host.CreateApplicationBuilder</c> gives <c>AddInfrastructure</c>). A non-empty token in an appsettings file
    /// stops the Worker at startup, whatever the provider, even when a later source (an environment variable, empty or
    /// not) overrides it; the refusal never names the token.
    /// </summary>
    [Theory]
    [InlineData("Development", "Fake", null)]
    [InlineData("Production", "", null)]
    [InlineData("Production", "CloudflareStream", null)]
    [InlineData("Production", "CloudflareStream", "")]
    [InlineData("Production", "CloudflareStream", "OVERRIDE_token-0123456789abcdefghij")]
    public async Task AVideoTokenInAnAppSettingsFile_StopsTheWorkerAtStartup_EvenWhenOverridden(string environment, string provider, string? overrideToken)
    {
        const string fileToken = "FILE_token-0123456789abcdefghijklmn";
        var directory = Directory.CreateTempSubdirectory("lp-worker-video-token-");
        try
        {
            var file = Path.Combine(directory.FullName, $"appsettings.{environment}.json");
            File.WriteAllText(file, $$"""{ "Video": { "CloudflareStream": { "ApiToken": "{{fileToken}}" } } }""");
            var settings = VideoSettings(provider);
            if (overrideToken is not null)
            {
                settings["Video:CloudflareStream:ApiToken"] = overrideToken;
            }

            using var host = TestWorkerHost.Build(environment, settings, appSettingsFile: file);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));

            var exception = await Assert.ThrowsAnyAsync<Exception>(() => host.StartAsync(timeout.Token));

            var text = exception.ToString();
            Assert.Contains("never from an appsettings file", text, StringComparison.Ordinal);
            Assert.DoesNotContain(fileToken, text, StringComparison.Ordinal);
            Assert.DoesNotContain("OVERRIDE_token", text, StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>The same composition with only an empty placeholder in the file and the token from another source starts.</summary>
    [Fact]
    public void AVideoTokenFromAnotherSource_PassesTheWorkersStartupValidation()
    {
        var directory = Directory.CreateTempSubdirectory("lp-worker-video-token-");
        try
        {
            var file = Path.Combine(directory.FullName, "appsettings.Production.json");
            File.WriteAllText(file, """{ "Video": { "CloudflareStream": { "ApiToken": "" } } }""");
            var settings = VideoSettings("CloudflareStream");
            settings["Video:CloudflareStream:ApiToken"] = "ENV_token-0123456789abcdefghijklmno";

            using var host = TestWorkerHost.Build("Production", settings, appSettingsFile: file);

            host.Services.GetRequiredService<IStartupValidator>().Validate();
            Assert.Equal("ENV_token-0123456789abcdefghijklmno", host.Services.GetRequiredService<IOptions<VideoOptions>>().Value.CloudflareStream.ApiToken);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>A well-formed Cloudflare Stream configuration without its token (the test adds it, or not).</summary>
    private static Dictionary<string, string?> VideoSettings(string? provider)
    {
        var settings = new Dictionary<string, string?>();
        if (!string.IsNullOrEmpty(provider))
        {
            settings["Video:Provider"] = provider;
            settings["Video:CloudflareStream:AccountId"] = "0123456789abcdef0123456789abcdef";
            settings["Video:CloudflareStream:CustomerCode"] = "abc123";
        }

        return settings;
    }

    [Fact]
    public async Task Readiness_WithUnreachableDependencies_IsUnhealthy_WithFixedDescriptionsOnly()
    {
        var logs = new CapturingLogs();
        using var host = TestWorkerHost.Build("Production", new Dictionary<string, string?>(), logs: logs);

        var report = await TestWorkerHost.ReadinessAsync(host);

        Assert.Equal(HealthStatus.Unhealthy, report.Status);
        Assert.Equal(
            new Dictionary<string, string?>
            {
                [WorkerReadinessChecks.Postgres] = "PostgreSQL is not reachable.",
                [WorkerReadinessChecks.Redis] = "Redis is not connected.",
                [WorkerReadinessChecks.KeyRing] = "The Data Protection key ring is not usable.",
                [WorkerReadinessChecks.HangfireSchemaCheck] = "The Hangfire schema could not be verified.",
            },
            report.Entries.ToDictionary(entry => entry.Key, entry => entry.Value.Description));
        Assert.All(report.Entries.Values, entry =>
        {
            Assert.Equal(HealthStatus.Unhealthy, entry.Status);
            Assert.Null(entry.Exception);
            Assert.Empty(entry.Data);
        });

        // The health-check log itself carries no exception and no connection detail.
        var healthLogs = logs.Entries.Where(entry => entry.Category.StartsWith("Microsoft.Extensions.Diagnostics.HealthChecks", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(healthLogs);
        Assert.All(healthLogs, entry =>
        {
            Assert.EndsWith(" ", entry.Text, StringComparison.Ordinal); // no exception appended
            Assert.DoesNotContain("Password", entry.Text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Host=", entry.Text, StringComparison.Ordinal);
        });
        Assert.DoesNotContain(logs.Entries, entry => entry.Text.Contains(ApiFactory.UnreachablePostgres, StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Entries, entry => entry.Text.Contains(TestCertificates.Shared.Password, StringComparison.Ordinal));
    }

    private sealed class CaptiveDependency(ITransactionRunner transactions)
    {
        public ITransactionRunner Transactions { get; } = transactions;
    }
}

/// <summary>
/// Own containers: these tests clear the key ring and fill the outbox. G1 S4b-1: the Hangfire schema is installed with
/// the reviewed scripts (the Worker's readiness requires it); these hosts are never started, so Hangfire never runs here.
/// </summary>
public sealed class WorkerHostApiFactory : ContainersApiFactory
{
    protected override Task OnMigratedAsync() => HangfireScripts.ProvisionAndInstallAsync(
        PostgresContainer, "learning_platform_tests", new Npgsql.NpgsqlConnectionStringBuilder(PostgresConnectionString).Username!);

    public string RedisConnectionString => RedisContainer is { } redis
        ? $"{redis.Hostname}:{redis.GetMappedPublicPort(6379)}"
        : ApiFactory.UnreachableRedis;
}

/// <summary>
/// G1 S4a against disposable PostgreSQL and Redis containers: the Worker never creates a Data Protection key and its
/// key-ring readiness fails closed until an API-like host has created one; readiness and the clock-skew measurement;
/// the backlog gauges (computed once per cycle, read from memory); one DI scope per cycle; no sensitive log content.
/// </summary>
public sealed class WorkerHostContainerTests(WorkerHostApiFactory factory) : IClassFixture<WorkerHostApiFactory>
{
    private const string KeysTable = "platform.data_protection_keys";
    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    private Dictionary<string, string?> ContainerSettings => new()
    {
        ["ConnectionStrings:Postgres"] = factory.PostgresConnectionString,
        ["ConnectionStrings:Redis"] = factory.RedisConnectionString,
    };

    [Fact]
    public void TheApiHost_StillGeneratesKeys()
    {
        Assert.True(factory.Services.GetRequiredService<IOptions<KeyManagementOptions>>().Value.AutoGenerateKeys);
    }

    [Fact]
    public async Task AnEmptyKeyRing_TheWorkerCreatesNoKey_FailsReadiness_ThenPassesOnceAnApiLikeHostCreatesOne()
    {
        _db.Execute($"DELETE FROM {KeysTable}");
        using var worker = TestWorkerHost.Build("Production", ContainerSettings);

        var before = await TestWorkerHost.ReadinessAsync(worker);
        var protector = worker.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("LearningPlatform.Tests.WorkerHost");
        Assert.ThrowsAny<Exception>(() => protector.Protect([1, 2, 3])); // no key, and none is generated

        Assert.Equal(HealthStatus.Unhealthy, before.Entries[WorkerReadinessChecks.KeyRing].Status);
        Assert.Equal(HealthStatus.Healthy, before.Entries[WorkerReadinessChecks.Postgres].Status);
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM {KeysTable}"));

        // An API-like host (the API's own Data Protection registration, key generation on) creates the first key.
        CreateKeyLikeTheApi();
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM {KeysTable}"));

        var after = await TestWorkerHost.ReadinessAsync(worker);

        Assert.Equal(HealthStatus.Healthy, after.Entries[WorkerReadinessChecks.KeyRing].Status);
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM {KeysTable}")); // still only the API's key
    }

    [Fact]
    public async Task AnExpiredOnlyKeyRing_FailsReadiness_AndTheWorkerCreatesNoReplacementKey()
    {
        _db.Execute($"DELETE FROM {KeysTable}");
        try
        {
            // One key, active and expired in the past, created explicitly (no automatic generation involved).
            var now = DateTimeOffset.UtcNow;
            using (var apiLike = ApiLikeProvider())
            {
                apiLike.GetRequiredService<IKeyManager>().CreateNewKey(now.AddDays(-100), now.AddDays(-10));
            }

            Assert.Equal("1", _db.Single($"SELECT count(*) FROM {KeysTable}"));
            using var worker = TestWorkerHost.Build("Production", ContainerSettings);

            var report = await TestWorkerHost.ReadinessAsync(worker);
            var protector = worker.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("LearningPlatform.Tests.WorkerHost");

            // No valid default key and no automatic generation: Data Protection refuses to protect (verified on .NET 10),
            // so the check fails closed with its fixed description and no exception.
            Assert.ThrowsAny<Exception>(() => protector.Protect([1, 2, 3]));
            var entry = report.Entries[WorkerReadinessChecks.KeyRing];
            Assert.Equal(HealthStatus.Unhealthy, entry.Status);
            Assert.Equal("The Data Protection key ring is not usable.", entry.Description);
            Assert.Null(entry.Exception);
            Assert.Equal(HealthStatus.Healthy, report.Entries[WorkerReadinessChecks.Postgres].Status);
            var key = Assert.Single(worker.Services.GetRequiredService<IKeyManager>().GetAllKeys());
            Assert.True(key.ExpirationDate < now);
            Assert.Equal("1", _db.Single($"SELECT count(*) FROM {KeysTable}")); // no replacement key created
        }
        finally
        {
            // The other tests start from an empty ring or create a fresh key (EnsureKey).
            _db.Execute($"DELETE FROM {KeysTable}");
        }
    }

    [Fact]
    public async Task Readiness_IsHealthy_AndReportsTheClockSkew_WithoutEnforcingAThreshold()
    {
        EnsureKey();

        // The application clock one hour ahead of PostgreSQL: reported, never a readiness failure.
        var ahead = new TestTimeProvider();
        ahead.FreezeAt(DateTimeOffset.UtcNow.AddHours(1));
        using var worker = TestWorkerHost.Build("Production", ContainerSettings, services => services.AddSingleton<TimeProvider>(ahead));

        var report = await TestWorkerHost.ReadinessAsync(worker);

        Assert.Equal(HealthStatus.Healthy, report.Status);
        Assert.All(report.Entries.Values, entry => Assert.Null(entry.Exception));
        var skew = Assert.IsType<double>(report.Entries[WorkerReadinessChecks.Postgres].Data[WorkerReadinessChecks.ClockSkewSeconds]);
        Assert.InRange(skew, 3600 - 60, 3600 + 60);
    }

    [Fact]
    public async Task ACycle_PublishesTheBacklogGauges_ReadingThemQueriesNothing_AndEachCycleHasItsOwnScope()
    {
        EnsureKey();
        _db.Execute("DELETE FROM notification.outbox_messages");
        var first = await TestAccounts.CreateAsync(factory);
        var second = await TestAccounts.CreateAsync(factory);
        var third = await TestAccounts.CreateAsync(factory);
        Insert(first.Id, "PasswordReset", "Pending", due: "now() - interval '90 seconds'");
        Insert(first.Id, "Invitation", "Pending", due: "now() - interval '30 seconds'");
        Insert(second.Id, "PasswordReset", "Pending", due: "now() + interval '10 minutes'");
        Insert(second.Id, "Invitation", "Pending", due: "now() - interval '1 hour'", expires: "now() - interval '1 minute'"); // swept
        Insert(third.Id, "PasswordReset", "Sent", due: "now() - interval '1 hour'");

        var commands = new CommandRecorder();
        var logs = new CapturingLogs();
        using var worker = TestWorkerHost.Build("Production", ContainerSettings, services =>
        {
            services.AddSingleton<IEmailSender, CapturingEmailSender>(); // deliverable, so the cycle runs (nothing is sent: the payloads are not real)
            services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(commands));
        }, logs);
        var meterFactory = worker.Services.GetRequiredService<IMeterFactory>();
        var gauges = new ConcurrentDictionary<string, List<(double Value, string? State)>>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == "LearningPlatform.Notification.Outbox" && ReferenceEquals(instrument.Meter.Scope, meterFactory)
                && instrument.GetType().Name.StartsWith("ObservableGauge", StringComparison.Ordinal))
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((i, v, tags, _) => Gauge(gauges, i.Name, v, tags));
        listener.SetMeasurementEventCallback<double>((i, v, tags, _) => Gauge(gauges, i.Name, v, tags));
        listener.Start();
        var runner = worker.Services.GetRequiredService<OutboxDispatchCycleRunner>();

        listener.RecordObservableInstruments();
        Assert.Empty(gauges); // nothing before the first cycle

        var result = await runner.RunOnceAsync();
        var firstCycleContexts = commands.Contexts.ToArray();
        commands.Reset();
        for (var i = 0; i < 5; i++)
        {
            listener.RecordObservableInstruments();
        }

        Assert.Empty(commands.Contexts); // five gauge reads, no database command
        Assert.Equal(1, result.Swept);
        Assert.Equal(10, gauges["learning_platform.outbox.backlog"].Count); // due and scheduled, five reads
        Assert.All(gauges["learning_platform.outbox.backlog"], m => Assert.Equal(m.State == "due" ? 2 : 1, m.Value));
        Assert.Equal(5, gauges["learning_platform.outbox.backlog"].Count(m => m.State == "scheduled"));
        Assert.InRange(gauges["learning_platform.outbox.oldest_due.age"][0].Value, 85, 150);
        Assert.InRange(gauges["learning_platform.outbox.database_clock_skew"][0].Value, -30, 30);
        Assert.Equal(5, gauges["learning_platform.outbox.oldest_due.age"].Count);

        // A second cycle gets a new scope: a new AppDbContext, and the first one was disposed with its scope.
        await runner.RunOnceAsync();
        var secondCycleContexts = commands.Contexts.ToArray();
        var firstContext = Assert.Single(firstCycleContexts.Distinct()); // every outbox statement of a cycle: one scope
        var secondContext = Assert.Single(secondCycleContexts.Distinct());
        Assert.NotSame(firstContext, secondContext);
        Assert.Throws<ObjectDisposedException>(() => firstContext.Model);

        // Nothing identifying or secret in any log of the host.
        Assert.All(logs.Entries, entry =>
        {
            foreach (var secret in new[]
            {
                first.Email, second.Email, third.Email, first.Id.ToString(), second.Id.ToString(), third.Id.ToString(),
                factory.PostgresConnectionString, TestCertificates.Shared.Password, "Password=",
            })
            {
                Assert.DoesNotContain(secret, entry.Text, StringComparison.OrdinalIgnoreCase);
            }
        });
    }

    private static void Gauge(
        ConcurrentDictionary<string, List<(double Value, string? State)>> gauges, string name, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        string? state = null;
        foreach (var tag in tags)
        {
            Assert.Equal("state", tag.Key); // the only tag of these gauges, with fixed values
            state = (string?)tag.Value;
        }

        gauges.GetOrAdd(name, _ => []).Add((value, state));
    }

    private void Insert(Guid user, string kind, string status, string due, string expires = "now() + interval '1 hour'") => _db.Execute(
        "INSERT INTO notification.outbox_messages (id, kind, recipient_user_id, protected_payload, status, created_at, expires_at, " +
        "status_changed_at, next_attempt_at, attempts, lease_until, claim_id) " +
        $"VALUES ('{Guid.NewGuid()}', '{kind}', '{user}', {(status == "Sent" ? "NULL" : "decode('0102030405', 'hex')")}, '{status}', " +
        $"now() - interval '2 hours', {expires}, now() - interval '2 hours', {due}, 0, NULL, NULL)");

    private void EnsureKey()
    {
        if (_db.Single($"SELECT count(*) FROM {KeysTable}") == "0")
        {
            CreateKeyLikeTheApi();
        }
    }

    /// <summary>A separate provider with the API's shared Data Protection registration (key generation on).</summary>
    private void CreateKeyLikeTheApi()
    {
        using var apiLike = ApiLikeProvider();
        Assert.True(apiLike.GetRequiredService<IOptions<KeyManagementOptions>>().Value.AutoGenerateKeys);
        apiLike.GetRequiredService<IDataProtectionProvider>().CreateProtector("LearningPlatform.Tests.WorkerHost").Protect([1, 2, 3]);
    }

    private ServiceProvider ApiLikeProvider()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = factory.PostgresConnectionString,
                ["ConnectionStrings:Redis"] = ApiFactory.UnreachableRedis,
                ["Localization:DefaultLanguage"] = "bn",
                ["DataProtection:Certificate:Path"] = TestCertificates.Shared.Path,
                ["DataProtection:Certificate:Password"] = TestCertificates.Shared.Password,
                ["Frontend:BaseUrl"] = "https://frontend.test",
            })
            .Build();
        return new ServiceCollection()
            .AddLogging()
            .AddSingleton<IHostEnvironment>(new TestHostEnvironment("Production"))
            .AddInfrastructure(configuration)
            .AddScoped<ICurrentUser, TestWorkerHost.SystemActor>()
            .AddSingleton<IRequestContext, TestWorkerHost.SystemActor>()
            .AddSingleton<ICurrentUserProfile, TestWorkerHost.SystemActor>()
            .BuildServiceProvider();
    }

    /// <summary>Records the context of every outbox command, to show which scope ran it.</summary>
    private sealed class CommandRecorder : DbCommandInterceptor
    {
        private readonly ConcurrentQueue<DbContext> _contexts = new();

        public IReadOnlyCollection<DbContext> Contexts => [.. _contexts];

        public void Reset() => _contexts.Clear();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Record(command, eventData);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Record(command, eventData);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
        {
            Record(command, eventData);
            return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
        }

        /// <summary>Only outbox statements: Data Protection reads its key ring through contexts of its own.</summary>
        private void Record(DbCommand command, CommandEventData eventData)
        {
            if (eventData.Context is { } context && command.CommandText.Contains("notification.outbox_messages", StringComparison.Ordinal))
            {
                _contexts.Enqueue(context);
            }
        }
    }
}
