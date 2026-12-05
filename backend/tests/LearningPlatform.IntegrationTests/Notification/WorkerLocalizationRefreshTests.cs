using LearningPlatform.Domain.Platform;
using LearningPlatform.Infrastructure.Platform.Localization;
using LearningPlatform.IntegrationTests.Infrastructure;
using LearningPlatform.IntegrationTests.Platform;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LearningPlatform.IntegrationTests.Notification;

/// <summary>
/// G1 finding N1: the Worker's localization refresh only reads. As in <see cref="WorkerHangfireApiFactory"/>, the roles
/// are provisioned, the migrations run as lp_migrator (SET ROLE lp_schema_owner) and the PROPOSED G1-6a Worker grants
/// applied (for localization: USAGE on schema <c>platform</c> and
/// column-level SELECT on <c>platform.settings (key, value)</c> and <c>platform.languages (code, english_name,
/// native_name, is_enabled, sort_order)</c>; no INSERT, UPDATE or DELETE). In addition, this fixture's API
/// host has no background localization refresh at all (review finding L2): the setting is seeded once, by the explicit
/// refresh in <see cref="ContainersApiFactory.InitializeAsync"/>, which completes before any test runs, so a test that
/// removes the setting can never be raced by the API re-creating it. The API's seeding is tested separately
/// (<c>LocalizationWithDatabaseTests</c>, with the API's normal composition).
/// </summary>
public sealed class WorkerLocalizationApiFactory : ContainersApiFactory
{
    private const string ApiRefreshService = "LearningPlatform.Infrastructure.Platform.Localization.LocalizationSettingsRefreshService";

    public string WorkerConnectionString { get; private set; } = string.Empty;

    protected override Task MigrateDatabaseAsync() => HangfireScripts.MigrateAsSchemaOwnerAndInstallAsync(
        PostgresContainer, PostgresContainer.GetConnectionString(), WorkerHangfireApiFactory.Database);

    protected override async Task OnMigratedAsync()
    {
        var superuser = PostgresContainer.GetConnectionString();
        var user = new Npgsql.NpgsqlConnectionStringBuilder(superuser).Username!;
        await HangfireScripts.ApplyProposedWorkerGrantsAsync(PostgresContainer, WorkerHangfireApiFactory.Database, user);
        WorkerConnectionString = HangfireScripts.As(superuser, "lp_worker", HangfireScripts.SetTestPassword(superuser, "lp_worker"));
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            // The service type is internal to Infrastructure, so it is matched by name; exactly one must be removed, so a
            // rename or a second registration fails this fixture instead of silently bringing the race back.
            var refresh = Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IHostedService)
                                                                && descriptor.ImplementationType?.FullName == ApiRefreshService);
            services.Remove(refresh);
        });
    }
}

/// <summary>
/// G1 finding N1, against a real database: the Worker host, built only through <c>AddLearningPlatformWorker</c>
/// (TestWorkerHost) and connected as <c>lp_worker</c> with SELECT-only grants, reads the stored default language, never
/// writes <c>platform.settings</c> (not even when the setting is missing) and, when a read is refused, logs only the
/// sanitized exception summary. No Worker host is started: each test calls the store's refresh directly.
/// </summary>
[Collection(HangfireCollection.Name)]
public sealed class WorkerLocalizationRefreshTests(WorkerLocalizationApiFactory factory) : IClassFixture<WorkerLocalizationApiFactory>
{
    private const string StoreCategory = "LearningPlatform.Infrastructure.Platform.Localization.LocalizationSettingsStore";
    private const string Key = PlatformSettingKeys.DefaultLanguage;
    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    /// <summary>The localization columns the Worker reads (G1-6a: column-level SELECT, nothing else).</summary>
    private static readonly Dictionary<string, string[]> ReadableColumns = new()
    {
        ["platform.settings"] = ["key", "value"],
        ["platform.languages"] = ["code", "english_name", "native_name", "is_enabled", "sort_order"],
    };

    [Fact]
    public void TheTestWorkerIdentity_CanOnlyReadTheLocalizationTables()
    {
        foreach (var (table, readable) in ReadableColumns)
        {
            // Exactly the readable columns, column by column (G1-6a); every other column of the table is unreadable.
            var columns = _db.Column($"SELECT attname FROM pg_attribute WHERE attrelid = '{table}'::regclass AND attnum > 0 AND NOT attisdropped");
            Assert.Subset(columns.ToHashSet(), readable.ToHashSet()); // every readable column exists
            foreach (var column in columns)
            {
                Assert.Equal(
                    readable.Contains(column) ? "True" : "False",
                    _db.Single($"SELECT has_column_privilege('lp_worker', '{table}', '{column}', 'SELECT')"));
                Assert.Equal("False", _db.Single($"SELECT has_column_privilege('lp_worker', '{table}', '{column}', 'INSERT')"));
                Assert.Equal("False", _db.Single($"SELECT has_column_privilege('lp_worker', '{table}', '{column}', 'UPDATE')"));
            }

            // No table-wide privilege of any kind (SELECT included: it is granted per column only).
            foreach (var privilege in new[] { "SELECT", "INSERT", "UPDATE", "DELETE", "TRUNCATE", "REFERENCES", "TRIGGER" })
            {
                Assert.Equal("False", _db.Single($"SELECT has_table_privilege('lp_worker', '{table}', '{privilege}')"));
            }
        }
    }

    [Fact]
    public async Task TheWorkerRefresh_WithSelectOnlyGrants_ReadsTheStoredDefaultLanguage_AndWritesNothing()
    {
        _db.Execute($"UPDATE platform.settings SET value = '\"en\"'::jsonb WHERE key = '{Key}'");
        try
        {
            var before = Setting();
            var logs = new CapturingLogs();
            using var host = BuildWorker("bn", logs);
            var store = host.Services.GetRequiredService<LocalizationSettingsStore>();

            Assert.True(await store.RefreshAsync()); // an INSERT would have failed with 42501 under these grants

            Assert.Equal("en", (await store.GetAsync()).DefaultLanguage); // the stored value, not the configured "bn"
            Assert.Equal(before, Setting()); // value, update time and author unchanged
            Assert.DoesNotContain(logs.Entries, entry => entry.Category == StoreCategory && entry.Level >= LogLevel.Warning);
        }
        finally
        {
            _db.Execute($"UPDATE platform.settings SET value = '\"bn\"'::jsonb WHERE key = '{Key}'");
        }
    }

    [Fact]
    public async Task TheWorkerRefresh_WithTheSettingMissing_UsesItsConfiguredDefault_AndDoesNotCreateTheSetting()
    {
        _db.Execute($"DELETE FROM platform.settings WHERE key = '{Key}'");
        try
        {
            var logs = new CapturingLogs();
            using var host = BuildWorker("en", logs);
            var store = host.Services.GetRequiredService<LocalizationSettingsStore>();

            Assert.True(await store.RefreshAsync());

            Assert.Equal("en", (await store.GetAsync()).DefaultLanguage);
            Assert.Equal("0", _db.Single($"SELECT count(*) FROM platform.settings WHERE key = '{Key}'")); // the API seeds, not the Worker
            var warning = Assert.Single(logs.Entries, entry => entry.Category == StoreCategory && entry.Level >= LogLevel.Warning);
            Assert.Contains("Stored default language", warning.Text, StringComparison.Ordinal);
            Assert.EndsWith(" ", warning.Text, StringComparison.Ordinal); // no exception attached
        }
        finally
        {
            _db.Execute($"""
                INSERT INTO platform.settings (key, value, updated_at, updated_by)
                VALUES ('{Key}', '"bn"'::jsonb, now(), NULL) ON CONFLICT (key) DO NOTHING
                """);
        }
    }

    [Fact]
    public async Task TheWorkerRefresh_WhenTheDatabaseRefusesTheRead_KeepsItsSettings_AndLogsOnlyTheSanitizedSummary()
    {
        _db.Execute("REVOKE SELECT (key, value) ON platform.settings FROM lp_worker"); // exactly the proposed grant
        try
        {
            var logs = new CapturingLogs();
            using var host = BuildWorker("bn", logs);
            var store = host.Services.GetRequiredService<LocalizationSettingsStore>();

            Assert.False(await store.RefreshAsync());

            Assert.Equal("bn", (await store.GetAsync()).DefaultLanguage); // the previous (configured) settings stay in use
            var warning = Assert.Single(logs.Entries, entry => entry.Category == StoreCategory && entry.Level >= LogLevel.Warning);
            Assert.Contains("Localization settings could not be loaded (", warning.Text, StringComparison.Ordinal);
            Assert.Contains("Npgsql.PostgresException [SQLSTATE 42501]", warning.Text, StringComparison.Ordinal);
            Assert.EndsWith(" ", warning.Text, StringComparison.Ordinal); // no exception attached
            AssertNoRawDetail(warning.Text, "permission denied", "table settings", "lp_worker", WorkerHangfireApiFactory.Database, "Password");
        }
        finally
        {
            _db.Execute("GRANT SELECT (key, value) ON platform.settings TO lp_worker"); // restored exactly as proposed
        }
    }

    private IHost BuildWorker(string configuredDefault, CapturingLogs logs) => TestWorkerHost.Build(
        "Production",
        new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = factory.WorkerConnectionString,
            ["Localization:DefaultLanguage"] = configuredDefault,
        },
        logs: logs);

    private List<string> Setting() =>
        _db.Column($"SELECT value::text || '|' || updated_at::text || '|' || coalesce(updated_by::text, '') FROM platform.settings WHERE key = '{Key}'");

    internal static void AssertNoRawDetail(string text, params string[] values)
    {
        foreach (var value in values)
        {
            Assert.DoesNotContain(value, text, StringComparison.OrdinalIgnoreCase);
        }
    }
}

/// <summary>
/// G1 finding N1, no database (an unreachable port): the Worker's composition makes the refresh read-only and sanitized,
/// keeps the configured values, and a failed refresh keeps the configured default and logs no raw exception. The API's
/// configuration is unchanged (tested in <c>LocalizationWithDatabaseTests</c>).
/// </summary>
public sealed class WorkerLocalizationCompositionTests
{
    private const string StoreCategory = "LearningPlatform.Infrastructure.Platform.Localization.LocalizationSettingsStore";

    [Fact]
    public void TheWorkerHost_ConfiguresAReadOnlySanitizedRefresh_WithTheConfiguredValues()
    {
        using var host = TestWorkerHost.Build("Production", new Dictionary<string, string?>
        {
            ["Localization:DefaultLanguage"] = "en",
            ["Localization:RefreshIntervalSeconds"] = "120",
        });

        var configuration = Assert.Single(host.Services.GetServices<LocalizationConfiguration>());

        Assert.False(configuration.SeedsDefaultLanguage);
        Assert.False(configuration.LogsExceptionDetails);
        Assert.Equal("en", configuration.DefaultLanguage);
        Assert.Equal(TimeSpan.FromSeconds(120), configuration.RefreshInterval);
    }

    [Fact]
    public async Task TheWorkerRefresh_WithAnUnreachableDatabase_KeepsTheConfiguredDefault_AndLogsNoRawException()
    {
        var logs = new CapturingLogs();
        using var host = TestWorkerHost.Build("Production", new Dictionary<string, string?> { ["Localization:DefaultLanguage"] = "en" }, logs: logs);
        var store = host.Services.GetRequiredService<LocalizationSettingsStore>();

        Assert.False(await store.RefreshAsync());

        Assert.Equal("en", (await store.GetAsync()).DefaultLanguage);
        var warning = Assert.Single(logs.Entries, entry => entry.Category == StoreCategory && entry.Level >= LogLevel.Warning);
        Assert.Contains("Localization settings could not be loaded (", warning.Text, StringComparison.Ordinal);
        Assert.Contains("Npgsql.NpgsqlException [transient yes]", warning.Text, StringComparison.Ordinal);
        Assert.EndsWith(" ", warning.Text, StringComparison.Ordinal); // no exception attached
        var unreachable = new Npgsql.NpgsqlConnectionStringBuilder(ApiFactory.UnreachablePostgres);
        WorkerLocalizationRefreshTests.AssertNoRawDetail(
            warning.Text, "Failed to connect", $"{unreachable.Host}:{unreachable.Port}", unreachable.Database!, "Password", " at ");
    }
}
