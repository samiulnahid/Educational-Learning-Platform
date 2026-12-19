using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Hangfire;
using Hangfire.PostgreSql;
using Hangfire.PostgreSql.Factories;
using Hangfire.Server;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Notification;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Domain.Notification;
using LearningPlatform.Infrastructure.Hosting;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.Infrastructure.Video;
using LearningPlatform.IntegrationTests.Infrastructure;
using LearningPlatform.IntegrationTests.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LearningPlatform.IntegrationTests.Notification;

/// <summary>
/// G1 S4b-1: own PostgreSQL and Redis containers, migrated; the roles provisioned and the Hangfire schema installed with
/// the reviewed scripts (psql, as in a deployment); the migrations run as lp_migrator with SET ROLE lp_schema_owner (the
/// proposed G1-6a migration model) and the PROPOSED G1-6a Worker grants applied
/// (database/scripts/roles/grant-g1-6-worker.PROPOSED.sql). The Worker hosts run
/// as <c>lp_worker</c>; the API host (superuser, as every other integration test) creates accounts, keys and messages.
/// </summary>
public sealed class WorkerHangfireApiFactory : ContainersApiFactory
{
    public const string Database = "learning_platform_tests";

    public string WorkerConnectionString { get; private set; } = string.Empty;

    public string RedisConnectionString => RedisContainer is { } redis
        ? $"{redis.Hostname}:{redis.GetMappedPublicPort(6379)}"
        : ApiFactory.UnreachableRedis;

    protected override Task MigrateDatabaseAsync() =>
        HangfireScripts.MigrateAsSchemaOwnerAndInstallAsync(PostgresContainer, PostgresContainer.GetConnectionString(), Database);

    protected override async Task OnMigratedAsync()
    {
        var superuser = PostgresContainer.GetConnectionString();
        var user = new Npgsql.NpgsqlConnectionStringBuilder(superuser).Username!;
        await HangfireScripts.ApplyProposedWorkerGrantsAsync(PostgresContainer, Database, user);
        WorkerConnectionString = HangfireScripts.As(superuser, "lp_worker", HangfireScripts.SetTestPassword(superuser, "lp_worker"));
    }
}

/// <summary>
/// G1 S4b-1: the Worker's Hangfire composition, built only through <c>AddLearningPlatformWorker</c> (TestWorkerHost):
/// the schema startup gate, the recurring dispatch job, sanitized failures kept without retry, Hangfire storage under the
/// restricted <c>lp_worker</c> role (cleanup and expiry included), shutdown, abandoned-job recovery, overlapping cycles in
/// two Worker hosts and the startup exit code. Measured behaviour is asserted, not assumed.
/// </summary>
[Collection(HangfireCollection.Name)]
public sealed class WorkerHangfireTests(WorkerHangfireApiFactory factory) : IClassFixture<WorkerHangfireApiFactory>
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(60);

    /// <summary>A Hangfire log entry ending in a type-only summary (<see cref="WorkerExceptionSummary"/>).</summary>
    private static readonly System.Text.RegularExpressions.Regex ExceptionSummaryOnly = new(
        @"\(exception details withheld: [\w.+`]+(?: \[[^\]]+\])?(?: <- [\w.+`]+(?: \[[^\]]+\])?)*\)\s*$",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    // ------------------------------------------------------------------ composition, recurring job and a real cycle

    [Fact]
    public async Task TheWorker_AsLpWorker_StartsHangfire_RegistersTheRecurringJob_AndATriggeredCycleSendsAMessage()
    {
        Reset();
        var account = await TestAccounts.CreateAsync(factory);
        var (messageId, token) = await IssueAndEnqueueAsync(account.Id);
        var emails = new GatedEmailSender();
        var logs = new CapturingLogs();
        using var host = BuildWorker(services => services.AddSingleton<IEmailSender>(emails), logs);
        var lastSuccess = new List<double>();
        using var listener = LastSuccessListener(host, lastSuccess);

        await StartAsync(host);
        try
        {
            // Composition: storage, activator and the hosted services in order (gate, registration, server last).
            var storage = Assert.IsAssignableFrom<PostgreSqlStorage>(host.Services.GetRequiredService<JobStorage>());
            Assert.Equal("SanitizingJobPerformer", host.Services.GetRequiredService<IBackgroundJobPerformer>().GetType().Name);
            Assert.Equal("WorkerPostgreSqlStorage", storage.GetType().Name);
            Assert.Equal("PostgreSQL storage (schema hangfire)", storage.ToString()); // L5: no host or database name
            Assert.Equal("WorkerJobActivator", JobActivator.Current.GetType().Name);
            var hosted = host.Services.GetServices<IHostedService>().Select(service => service.GetType().Name).ToList();
            Assert.Equal(
                ["HangfireSchemaStartupGate", "RecurringJobRegistration", "BackgroundJobServerHostedService"],
                hosted.Where(name => name is "HangfireSchemaStartupGate" or "RecurringJobRegistration" or "BackgroundJobServerHostedService"));
            Assert.Equal("BackgroundJobServerHostedService", hosted[^1]);
            Assert.True(hosted.IndexOf("HangfireSchemaStartupGate") < hosted.IndexOf("RecurringJobRegistration"));

            // The server and the recurring job (every minute, UTC, default queue).
            await Until(() => _db.Single("SELECT count(*) FROM hangfire.server") == "1");
            var recurring = Hash($"recurring-job:{WorkerHangfire.OutboxDispatchJobId}");
            Assert.Equal("* * * * *", recurring["Cron"]);
            Assert.Equal("UTC", recurring["TimeZoneId"]);
            Assert.Equal("default", recurring["Queue"]);
            Assert.Contains("OutboxDispatchJob", recurring["Job"], StringComparison.Ordinal);

            // OB-61: the second recurring job, hourly (UTC).
            var cleanup = Hash($"recurring-job:{WorkerHangfire.AssetObjectCleanupJobId}");
            Assert.Equal("0 * * * *", cleanup["Cron"]);
            Assert.Equal("UTC", cleanup["TimeZoneId"]);
            Assert.Equal("default", cleanup["Queue"]);
            Assert.Contains("AssetObjectCleanupJob", cleanup["Job"], StringComparison.Ordinal);
            Assert.Equal(
                [$"recurring-job:{WorkerHangfire.AssetObjectCleanupJobId}", $"recurring-job:{WorkerHangfire.OutboxDispatchJobId}"],
                _db.Column("SELECT DISTINCT key FROM hangfire.hash WHERE key LIKE 'recurring-job:%' ORDER BY key"));
            var server = _db.Single("SELECT data::text FROM hangfire.server");
            Assert.Contains("\"WorkerCount\": 1", server, StringComparison.Ordinal);

            // A triggered occurrence runs one real cycle: the message is sent, the job succeeds.
            var jobId = Trigger(host);
            await Until(() => State(jobId) == "Succeeded");
            await Until(() => _db.Single($"SELECT status FROM notification.outbox_messages WHERE id = '{messageId}'") == "Sent");
            Assert.Equal(account.Email, Assert.Single(emails.Messages).ToAddress);
            Assert.Equal("[null]", _db.Single($"SELECT arguments::text FROM hangfire.job WHERE id = {jobId}")); // only the token

            // D-10: the last-success gauge reports after a successful cycle, from memory.
            listener.RecordObservableInstruments();
            Assert.NotEmpty(lastSuccess);
            Assert.InRange(lastSuccess[^1], 0, 60);
        }
        finally
        {
            await StopAsync(host);
        }

        Assert.Equal("0", _db.Single("SELECT count(*) FROM hangfire.server")); // removed on a graceful stop

        // Nothing identifying or secret anywhere in Hangfire's tables or the host's log.
        var stored = HangfireText();
        AssertNoSecret(stored, account.Email, account.Id.ToString(), token, messageId.ToString());
        Assert.All(logs.Entries, entry => AssertNoSecret(entry.Text, account.Email, account.Id.ToString(), token, factory.WorkerConnectionString, "Password="));
        Assert.All(
            logs.Entries.Where(entry => entry.Level >= LogLevel.Information),
            entry => AssertNoSecret(entry.Text, WorkerHangfireApiFactory.Database, "Host:", "DB:", "tcp://"));
    }

    // ------------------------------------------------------------------ OB-61: the hourly object cleanup

    [Fact]
    public async Task TheCleanupJob_AsLpWorker_ClaimsADueObject_RecordsAFailedDeleteWithAFixedCode_AndSucceeds()
    {
        Reset();
        // A reservation that expired long ago (nothing references it). The Worker has no file storage configured, so its
        // delete fails: the failure is recorded with a fixed code, the row stays claimed, and the run itself succeeds.
        var key = "content-assets/" + Guid.NewGuid().ToString("N");
        _db.Execute($"""
            INSERT INTO content.asset_objects (storage_key, state, expires_at, state_changed_at, created_at)
            VALUES ('{key}', 'Pending', now() - interval '2 hours', now() - interval '3 hours', now() - interval '3 hours')
            """);
        var logs = new CapturingLogs();
        using var host = BuildWorker(_ => { }, logs);
        await StartAsync(host);
        try
        {
            var jobId = ((IRecurringJobManagerV2)host.Services.GetRequiredService<IRecurringJobManager>()).TriggerJob(WorkerHangfire.AssetObjectCleanupJobId)
                ?? throw new InvalidOperationException("The cleanup job was not triggered.");
            await Until(() => State(jobId) == "Succeeded");

            Assert.Equal("Deleting|1|storage_unavailable|true", _db.Single(
                $"SELECT state || '|' || attempts || '|' || last_error_code || '|' || (claim_id IS NOT NULL) FROM content.asset_objects WHERE storage_key = '{key}'"));
            Assert.Equal("[null]", _db.Single($"SELECT arguments::text FROM hangfire.job WHERE id = {jobId}")); // only the token
        }
        finally
        {
            await StopAsync(host);
        }

        // Counts only: the key is never logged by the job.
        Assert.Contains(logs.Entries, entry => entry.Text.Contains("Asset object cleanup ended", StringComparison.Ordinal) && entry.Text.Contains("failed 1", StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Entries, entry => entry.Category.EndsWith("AssetObjectCleanupJob", StringComparison.Ordinal) && entry.Text.Contains(key, StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ L3.2a B2 (D1): the video status sync

    [Fact]
    public async Task TheVideoStatusSync_IsScheduledEveryMinute_OnlyWithCloudflareStream_AndIsRemovedOtherwise()
    {
        Reset();
        var transport = new RefusingHandler();
        var logs = new CapturingLogs();

        // CloudflareStream configured with placeholders; the transport is a stub, so nothing can reach the network.
        var settings = WorkerSettings(factory.WorkerConnectionString);
        settings["Video:Provider"] = "CloudflareStream";
        settings["Video:CloudflareStream:AccountId"] = new string('0', 32);
        settings["Video:CloudflareStream:CustomerCode"] = "placeholder";
        settings["Video:CloudflareStream:ApiToken"] = "placeholder-token-not-real";
        using (var host = TestWorkerHost.Build(
                   "Production", settings, services => services.AddSingleton(new CloudflareStreamTransport(transport)), logs))
        {
            await StartAsync(host);
            try
            {
                var sync = Hash($"recurring-job:{WorkerHangfire.VideoStatusSyncJobId}");
                Assert.Equal("* * * * *", sync["Cron"]);
                Assert.Equal("UTC", sync["TimeZoneId"]);
                Assert.Equal("default", sync["Queue"]);
                Assert.Contains("VideoStatusSyncJob", sync["Job"], StringComparison.Ordinal);

                // A triggered run as lp_worker: nothing is due in this database, so it claims nothing and calls nothing.
                var jobId = ((IRecurringJobManagerV2)host.Services.GetRequiredService<IRecurringJobManager>()).TriggerJob(WorkerHangfire.VideoStatusSyncJobId)
                    ?? throw new InvalidOperationException("The video status sync was not triggered.");
                await Until(() => State(jobId) == "Succeeded");
                Assert.Equal("[null]", _db.Single($"SELECT arguments::text FROM hangfire.job WHERE id = {jobId}")); // only the token
            }
            finally
            {
                await StopAsync(host);
            }
        }

        Assert.Equal(0, transport.Calls);
        Assert.Contains(logs.Entries, entry => entry.Text.Contains("Video status synchronization ended (Completed): claimed 0", StringComparison.Ordinal));
        AssertNoSecret(HangfireText(), "placeholder-token-not-real");
        Assert.All(logs.Entries, entry => AssertNoSecret(entry.Text, "placeholder-token-not-real"));

        // The default configuration (no provider): the job is removed and nothing is ever polled.
        using (var host = BuildWorker(_ => { }))
        {
            await StartAsync(host);
            try
            {
                Assert.Equal(
                    [$"recurring-job:{WorkerHangfire.AssetObjectCleanupJobId}", $"recurring-job:{WorkerHangfire.OutboxDispatchJobId}"],
                    _db.Column("SELECT DISTINCT key FROM hangfire.hash WHERE key LIKE 'recurring-job:%' ORDER BY key"));
            }
            finally
            {
                await StopAsync(host);
            }
        }
    }

    /// <summary>A Cloudflare transport that refuses every request and counts it (nothing may reach the network).</summary>
    private sealed class RefusingHandler : HttpMessageHandler
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            throw new InvalidOperationException("No request may leave the test.");
        }
    }

    // ------------------------------------------------------------------ failures: sanitized, not retried, kept

    [Fact]
    public async Task AFailingCycle_EndsFailed_WithoutRetry_StoresOnlyTheSanitizedFailure_AndIsKeptByTheExpiryUnderLpWorker()
    {
        Reset();
        var failing = new SensitiveFailure();
        var logs = new CapturingLogs();
        using var host = BuildWorker(services =>
        {
            services.AddSingleton<IEmailSender>(new GatedEmailSender());
            services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(failing));
        }, logs);

        string succeededId, failedId;
        await StartAsync(host);
        try
        {
            succeededId = Trigger(host);
            await Until(() => State(succeededId) == "Succeeded");

            failing.Enabled = true;
            failedId = Trigger(host);
            await Until(() => State(failedId) == "Failed");
            failing.Enabled = false;
            await Task.Delay(TimeSpan.FromSeconds(3)); // a retry would be scheduled at once: none is
        }
        finally
        {
            await StopAsync(host);
        }

        // No retry: exactly Enqueued, Processing, Failed; no retry counter; no scheduled re-run.
        Assert.Equal(["Enqueued", "Processing", "Failed"], _db.Column($"SELECT name FROM hangfire.state WHERE jobid = {failedId} ORDER BY id"));
        Assert.Equal("Failed", State(failedId));
        Assert.Empty(_db.Column($"SELECT value FROM hangfire.jobparameter WHERE jobid = {failedId} AND name = 'RetryCount'"));

        // D-6: the Failed state holds the fixed exception only; the original message is nowhere in Hangfire's tables.
        var failedState = _db.Single($"SELECT data::text FROM hangfire.state WHERE jobid = {failedId} AND name = 'Failed'");
        Assert.Contains(typeof(OutboxDispatchCycleFailedException).FullName!, failedState, StringComparison.Ordinal);
        Assert.Contains("The outbox dispatch cycle failed. Details are in the Worker log (exception type only).", failedState, StringComparison.Ordinal);
        AssertNoSecret(HangfireText(), SensitiveFailure.Secrets);

        // The log names the exception type only.
        Assert.Contains(logs.Entries, entry => entry.Text.Contains("The outbox dispatch cycle failed (System.InvalidOperationException)", StringComparison.Ordinal));
        Assert.All(logs.Entries, entry => AssertNoSecret(entry.Text, SensitiveFailure.Secrets));

        // D-7: a Failed job has no expiry; the expiry run (as lp_worker) deletes an expired Succeeded job and keeps it.
        Assert.Equal("<null>", _db.Single($"SELECT expireat FROM hangfire.job WHERE id = {failedId}"));
        Assert.NotEqual("<null>", _db.Single($"SELECT expireat FROM hangfire.job WHERE id = {succeededId}"));
        _db.Execute($"UPDATE hangfire.job SET expireat = now() - interval '1 minute' WHERE id = {succeededId}");

        await RunStorageComponentsAsLpWorkerAsync();

        Assert.Empty(_db.Column($"SELECT id FROM hangfire.job WHERE id = {succeededId}"));
        Assert.Equal("Failed", State(failedId));
    }

    [Fact]
    public async Task HangfireStorage_UnderLpWorker_NeedsOnlyTheGrantedDml_ForEveryOperationItPerforms()
    {
        Reset();
        HangfireTestLogging.Discard();
        var storage = WorkerStorage();
        var client = new BackgroundJobClient(storage);

        // Client: create and enqueue (job, state, parameters, queue).
        var jobId = client.Enqueue<OutboxDispatchJob>(job => job.RunAsync(CancellationToken.None));
        using (var connection = storage.GetConnection())
        {
            // Server registry and heartbeats, the watchdog's removal of a timed-out server.
            connection.AnnounceServer("probe-live", new ServerContext { Queues = ["default"], WorkerCount = 1 });
            connection.Heartbeat("probe-live");
            connection.AnnounceServer("probe-dead", new ServerContext { Queues = ["default"], WorkerCount = 1 });
            _db.Execute("UPDATE hangfire.server SET lastheartbeat = now() - interval '1 hour' WHERE id = 'probe-dead'");
            Assert.Equal(1, connection.RemoveTimedOutServers(TimeSpan.FromMinutes(5)));
            connection.RemoveServer("probe-live");

            // Fetch, requeue and remove (the queue's update and delete).
            using (var fetched = connection.FetchNextJob(["default"], CancellationToken.None))
            {
                Assert.Equal(jobId, fetched.JobId);
                fetched.Requeue();
            }

            using (var fetched = connection.FetchNextJob(["default"], CancellationToken.None))
            {
                fetched.RemoveFromQueue();
            }

            // Distributed lock (hangfire.lock): held, a second connection cannot take it; released, it can.
            using (connection.AcquireDistributedLock("probe-lock", TimeSpan.FromSeconds(5)))
            {
                using var other = storage.GetConnection();
                Assert.Throws<PostgreSqlDistributedLockException>(() => other.AcquireDistributedLock("probe-lock", TimeSpan.FromSeconds(1)));
            }

            using (var other = storage.GetConnection())
            using (other.AcquireDistributedLock("probe-lock", TimeSpan.FromSeconds(5)))
            {
            }

            // Hashes, sets, lists and counters (recurring and statistics data), with expiry.
            using (var transaction = connection.CreateWriteTransaction())
            {
                transaction.SetRangeInHash("probe-hash", [new KeyValuePair<string, string>("field", "value")]);
                transaction.AddToSet("probe-set", "member", 1);
                transaction.InsertToList("probe-list", "item");
                transaction.IncrementCounter("stats:probe");
                transaction.ExpireJob(jobId, TimeSpan.FromMinutes(-1));
                transaction.Commit();
            }

            Assert.Equal("value", connection.GetAllEntriesFromHash("probe-hash")["field"]);
            Assert.Contains("member", connection.GetAllItemsFromSet("probe-set"));
        }

        _ = storage.GetMonitoringApi().FailedJobs(0, 10);

        // Storage-wide maintenance (expiry deletes, counter aggregation) as lp_worker.
        await RunStorageComponentsAsLpWorkerAsync();

        Assert.Empty(_db.Column($"SELECT id FROM hangfire.job WHERE id = {jobId}")); // expired and deleted
        Assert.Equal("0", _db.Single("SELECT count(*) FROM hangfire.counter WHERE key = 'stats:probe'")); // aggregated
        Assert.NotEmpty(_db.Column("SELECT value FROM hangfire.aggregatedcounter WHERE key = 'stats:probe'"));
        Assert.Equal("0", _db.Single("SELECT count(*) FROM hangfire.server"));

        // L3: the version table is read-only for lp_worker, and none of the above needed more: it is unchanged.
        Assert.Equal("42501", HangfireScripts.SqlState(factory.WorkerConnectionString, "UPDATE hangfire.\"schema\" SET version = version"));
        Assert.Equal("42501", HangfireScripts.SqlState(factory.WorkerConnectionString, "DELETE FROM hangfire.\"schema\""));
        Assert.Equal("42501", HangfireScripts.SqlState(factory.WorkerConnectionString, "INSERT INTO hangfire.\"schema\" VALUES (24)"));
        Assert.Equal(["23"], _db.Column("SELECT version FROM hangfire.\"schema\""));
    }

    // ------------------------------------------------------------------ the startup gate and readiness

    public static TheoryData<string, string> SchemaMismatches => new()
    {
        { "missing", "DROP SCHEMA hangfire CASCADE" },
        { "older", "UPDATE hangfire.\"schema\" SET version = 22" },
        { "newer", "UPDATE hangfire.\"schema\" SET version = 24" },
        { "extra row", "INSERT INTO hangfire.\"schema\" VALUES (24)" },
        { "extra index", "CREATE INDEX extra_index ON hangfire.job (createdat)" },
        { "missing table", "DROP TABLE hangfire.aggregatedcounter" },
    };

    [Theory]
    [MemberData(nameof(SchemaMismatches))]
    public async Task AMissingOrMismatchedSchema_StopsTheWorkerBeforeHangfireStarts_WithAFixedMessage(string name, string change)
    {
        var connectionString = InstalledDatabase(out _);
        new TestDatabase(connectionString).Execute(change);
        var logs = new CapturingLogs();
        using var host = TestWorkerHost.Build("Production", WorkerSettings(connectionString), logs: logs);

        var readiness = await TestWorkerHost.ReadinessAsync(host);
        using var timeout = new CancellationTokenSource(Wait);
        var exception = await Assert.ThrowsAsync<WorkerStartupRefusedException>(() => host.StartAsync(timeout.Token));

        Assert.Equal("The Hangfire schema does not match the required version 23 and object fingerprint.", exception.Message);
        Assert.Null(exception.InnerException);
        var entry = readiness.Entries[WorkerReadinessChecks.HangfireSchemaCheck];
        Assert.Equal(HealthStatus.Unhealthy, entry.Status);
        Assert.Equal("The Hangfire schema does not match the required version.", entry.Description);
        Assert.Null(entry.Exception);
        Assert.Contains(logs.Entries, log => log.Level == LogLevel.Critical && log.Text.Contains("Worker startup refused", StringComparison.Ordinal));
        if (name != "missing")
        {
            Assert.Equal("0", new TestDatabase(connectionString).Single("SELECT count(*) FROM hangfire.server")); // no server started
            Assert.Equal("0", new TestDatabase(connectionString).Single("SELECT count(*) FROM hangfire.hash")); // no recurring job
        }
    }

    [Fact]
    public async Task AnUnreachableDatabase_StopsTheWorker_WithoutAnyConnectionDetail()
    {
        var logs = new CapturingLogs();
        using var host = TestWorkerHost.Build(
            "Production",
            new Dictionary<string, string?> { ["ConnectionStrings:Postgres"] = ApiFactory.UnreachablePostgres + ";Timeout=3" },
            logs: logs);
        using var timeout = new CancellationTokenSource(Wait);

        var exception = await Assert.ThrowsAsync<WorkerStartupRefusedException>(() => host.StartAsync(timeout.Token));

        Assert.Equal("The Hangfire schema could not be verified: PostgreSQL could not be queried.", exception.Message);
        Assert.Null(exception.InnerException);
        var refusal = Assert.Single(logs.Entries, log => log.Text.Contains("Worker startup refused", StringComparison.Ordinal));
        Assert.Contains("(Npgsql.NpgsqlException)", refusal.Text, StringComparison.Ordinal);
        Assert.EndsWith(" ", refusal.Text, StringComparison.Ordinal); // no exception attached to the entry
    }

    [Fact]
    public async Task Readiness_HasFourChecks_AndTheSchemaCheckIsHealthyAtVersion23_AsLpWorker()
    {
        using var host = BuildWorker(_ => { });

        var report = await TestWorkerHost.ReadinessAsync(host);

        Assert.Equal(
            [WorkerReadinessChecks.Postgres, WorkerReadinessChecks.Redis, WorkerReadinessChecks.KeyRing, WorkerReadinessChecks.HangfireSchemaCheck],
            report.Entries.Keys);
        var entry = report.Entries[WorkerReadinessChecks.HangfireSchemaCheck];
        Assert.Equal(HealthStatus.Healthy, entry.Status);
        Assert.Equal("The Hangfire schema is version 23.", entry.Description);
    }

    [Fact]
    public async Task TheRealWorkerExecutable_ExitsWithCode1_WhenItRefusesToStart()
    {
        var worker = FindWorkerAssembly();
        var start = new ProcessStartInfo("dotnet", [worker])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(worker)!,
        };
        start.Environment["DOTNET_ENVIRONMENT"] = "Production";
        start.Environment["ConnectionStrings__Postgres"] = ApiFactory.UnreachablePostgres + ";Timeout=3";
        start.Environment["ConnectionStrings__Redis"] = ApiFactory.UnreachableRedis;
        start.Environment["DataProtection__Certificate__Path"] = TestCertificates.Shared.Path;
        start.Environment["DataProtection__Certificate__Password"] = TestCertificates.Shared.Password;
        start.Environment["Frontend__BaseUrl"] = "https://frontend.test";
        start.Environment.Remove("DOTNET_STARTUP_HOOKS");

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        await process.WaitForExitAsync(timeout.Token);
        var output = await stdout + await stderr;

        Assert.True(output.Contains("refused to start", StringComparison.Ordinal), output);
        Assert.Contains("Worker startup refused: the Hangfire schema could not be verified", output, StringComparison.Ordinal);
        Assert.DoesNotContain("terminated unexpectedly", output, StringComparison.Ordinal);
        Assert.Equal(1, process.ExitCode);
        Assert.DoesNotContain(TestCertificates.Shared.Password, output, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ shutdown

    [Fact]
    public async Task AGracefulStop_DuringASend_LetsTheCycleRecordTheOutcome_AndRemovesTheServer()
    {
        Reset();
        var account = await TestAccounts.CreateAsync(factory);
        var (messageId, _) = await IssueAndEnqueueAsync(account.Id);
        var sending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var emails = new GatedEmailSender
        {
            // The provider call is in flight and ignores cancellation until released.
            Behavior = async (_, _) =>
            {
                sending.TrySetResult();
                await release.Task;
            },
        };
        using var host = BuildWorker(services => services.AddSingleton<IEmailSender>(emails));
        await StartAsync(host);

        var jobId = Trigger(host);
        await sending.Task.WaitAsync(Wait);
        var stopwatch = Stopwatch.StartNew();
        var stopping = StopAsync(host);
        await Task.Delay(TimeSpan.FromSeconds(5));
        Assert.False(stopping.IsCompleted); // the host waits for the in-flight cycle
        release.SetResult();
        await stopping.WaitAsync(TimeSpan.FromSeconds(150));
        stopwatch.Stop();

        Assert.InRange(stopwatch.Elapsed, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30));
        Assert.Equal("Sent", _db.Single($"SELECT status FROM notification.outbox_messages WHERE id = '{messageId}'"));
        Assert.Equal("Succeeded", State(jobId));
        Assert.Equal("0", _db.Single("SELECT count(*) FROM hangfire.server"));
    }

    [Fact]
    public async Task AJobIgnoringCancellation_IsCancelledAfterStopTimeout_AndTheHostStopsAtTheHangfireShutdownTimeout()
    {
        Reset();
        StubbornTestJob.Reset();
        using var host = BuildWorker(services => services.AddSingleton<IEmailSender>(new GatedEmailSender()));
        await StartAsync(host);
        var jobId = host.Services.GetRequiredService<IBackgroundJobClient>().Enqueue<StubbornTestJob>(job => job.RunAsync(CancellationToken.None));
        await StubbornTestJob.Started.Task.WaitAsync(Wait);

        var stopwatch = Stopwatch.StartNew();
        StubbornTestJob.StopRequestedAt = stopwatch;
        await StopAsync(host).WaitAsync(TimeSpan.FromSeconds(170));
        stopwatch.Stop();

        try
        {
            // Measured: the job's token is cancelled shortly after the stop (Hangfire's StopTimeout, default 0.5 s), and
            // the host gives up on a job that ignores it at the 120-second Hangfire ShutdownTimeout, within the 150-second
            // host limit. The job then stays Processing: an abandoned job (see the recovery test).
            Assert.True(StubbornTestJob.CancelledAfter is not null, "The job's token was never cancelled.");
            Assert.InRange(StubbornTestJob.CancelledAfter!.Value, TimeSpan.Zero, TimeSpan.FromSeconds(5));
            Assert.InRange(stopwatch.Elapsed, TimeSpan.FromSeconds(115), TimeSpan.FromSeconds(150));
            Assert.Equal("Processing", State(jobId));
        }
        finally
        {
            StubbornTestJob.Release.SetResult();
        }
    }

    // ------------------------------------------------------------------ start order (review finding I2)

    [Fact]
    public async Task TheRecurringJobAndTheHangfireServer_StartOnlyAfterTheSchemaGateCompletes()
    {
        Reset();
        var logs = new CapturingLogs();
        using var host = BuildWorker(_ => { }, logs);

        // Hold the version table: the gate's version read blocks until the lock is released.
        await using var blocker = new Npgsql.NpgsqlConnection(factory.PostgresConnectionString);
        await blocker.OpenAsync();
        var transaction = await blocker.BeginTransactionAsync();
        await using (var lockTable = new Npgsql.NpgsqlCommand("LOCK TABLE hangfire.\"schema\" IN ACCESS EXCLUSIVE MODE", blocker, transaction))
        {
            await lockTable.ExecuteNonQueryAsync();
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        var start = host.StartAsync(timeout.Token);
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(8));

            Assert.False(start.IsCompleted, "The host finished starting while the gate was still waiting.");
            Assert.Equal("0", _db.Single("SELECT count(*) FROM hangfire.server")); // no Hangfire server yet
            Assert.Equal("0", _db.Single("SELECT count(*) FROM hangfire.hash")); // no recurring job registered yet
            Assert.DoesNotContain(logs.Entries, entry => entry.Category.StartsWith("Hangfire", StringComparison.Ordinal));

            await transaction.RollbackAsync();
            await start;
            await Until(() => _db.Single("SELECT count(*) FROM hangfire.server") == "1");

            var entries = logs.Entries.ToList();
            var verified = entries.FindIndex(entry => entry.Text.Contains("Hangfire schema verified", StringComparison.Ordinal));
            var firstHangfire = entries.FindIndex(entry => entry.Category.StartsWith("Hangfire", StringComparison.Ordinal));
            Assert.InRange(verified, 0, int.MaxValue);
            Assert.InRange(firstHangfire, verified + 1, int.MaxValue);
        }
        finally
        {
            await transaction.DisposeAsync();
            await StopAsync(host);
        }
    }

    // ------------------------------------------------------------------ the logging boundary (review finding L5)

    [Fact]
    public async Task ADatabaseOutage_WhileTheWorkerRuns_LogsAndStoresOnlySanitizedDiagnostics_AndTheWorkerRecovers()
    {
        Reset();
        var direct = new Npgsql.NpgsqlConnectionStringBuilder(factory.WorkerConnectionString);
        await using var proxy = new TcpOutageProxy(direct.Host!, direct.Port);
        var viaProxy = new Npgsql.NpgsqlConnectionStringBuilder(factory.WorkerConnectionString)
        {
            Host = "127.0.0.1", Port = proxy.Port, Timeout = 3, CommandTimeout = 10,
        }.ConnectionString;
        var logs = new CapturingLogs();
        var settings = WorkerSettings(viaProxy);
        // G1 finding N1: the localization refresh runs every 2 s here, so it also fails inside the outage window; the
        // Worker's refresh logs only the exception summary, and the assertions below cover its entries too.
        settings["Localization:RefreshIntervalSeconds"] = "2";
        using var host = TestWorkerHost.Build(
            "Production", settings, services => services.AddSingleton<IEmailSender>(new GatedEmailSender()), logs);

        await StartAsync(host);
        string recoveredJob;
        try
        {
            await Until(() => _db.Single("SELECT count(*) FROM hangfire.server") == "1");

            proxy.Break();

            // A dispatch cycle during the outage fails; the job logs the summary only.
            await using (var scope = host.Services.CreateAsyncScope())
            {
                var job = scope.ServiceProvider.GetRequiredService<OutboxDispatchJob>();
                await Assert.ThrowsAsync<OutboxDispatchCycleFailedException>(() => job.RunAsync(CancellationToken.None));
            }

            // Hangfire's own processes (fetching, heartbeats, schedulers) fail too and log through the sanitizing provider.
            await Until(
                () => logs.Entries.Any(entry => entry.Category.StartsWith("Hangfire", StringComparison.Ordinal)
                                                && entry.Text.Contains("exception details withheld", StringComparison.Ordinal)),
                TimeSpan.FromSeconds(90));

            // The Worker's localization refresh fails too, with the summary only (G1 finding N1).
            await Until(
                () => logs.Entries.Any(entry => entry.Category.EndsWith(".LocalizationSettingsStore", StringComparison.Ordinal)
                                                && entry.Text.Contains("Localization settings could not be loaded (", StringComparison.Ordinal)),
                TimeSpan.FromSeconds(30));

            proxy.Restore();
            recoveredJob = Trigger(host);
            await Until(() => State(recoveredJob) == "Succeeded", TimeSpan.FromSeconds(120));
        }
        finally
        {
            proxy.Restore();
            await StopAsync(host);
        }

        var entries = logs.Entries.ToList();
        // The job's own entry: actionable (the exception chain's types and Npgsql's transient flag), nothing more.
        Assert.Contains(entries, entry => entry.Level == LogLevel.Error
            && entry.Text.Contains("The outbox dispatch cycle failed (", StringComparison.Ordinal)
            && entry.Text.Contains("Npgsql.NpgsqlException [transient yes]", StringComparison.Ordinal));
        var hangfireFailures = entries.Where(entry => entry.Category.StartsWith("Hangfire", StringComparison.Ordinal)
                                                       && entry.Text.Contains("exception details withheld", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(hangfireFailures);
        // Which Hangfire component reports the outage first varies (a storage call, the distributed lock of a background
        // process), so the exception types vary too. Every summary must be exception types only, each with the optional
        // SQLSTATE or transient flag, and no message text.
        Assert.All(hangfireFailures, entry => Assert.True(ExceptionSummaryOnly.IsMatch(entry.Text), $"not a type-only summary: {entry.Text}"));

        // Credentials: never, at any level. Infrastructure details: never at the levels the Worker's configuration
        // emits (Information and above; appsettings.json). EF Core's Debug-level connection events, which name the
        // database and server, are below that level.
        var credentials = new[] { direct.Password!, factory.WorkerConnectionString, viaProxy, "Password=" };
        var infrastructure = new[]
        {
            $"{direct.Host}:{direct.Port}", $"127.0.0.1:{proxy.Port}", $"localhost:{proxy.Port}", "tcp://",
            WorkerHangfireApiFactory.Database, "lp_worker", "Host:", "DB:",
        };
        Assert.All(entries, entry => AssertNoSecret(entry.Text, credentials));
        Assert.All(entries.Where(entry => entry.Level >= LogLevel.Information), entry => AssertNoSecret(entry.Text, infrastructure));
        AssertNoSecret(HangfireText(), [.. credentials, .. infrastructure]);
    }

    [Fact]
    public async Task AJobThatCannotBeActivated_StoresAndLogsOnlyTheSanitizedSummary_WithOrWithoutRetries()
    {
        Reset();
        var logs = new CapturingLogs();
        using var host = BuildWorker(
            services => services.AddScoped<ActivationFailureDependency>(
                _ => throw new InvalidOperationException(string.Join("; ", SensitiveFailure.Secrets))),
            logs);

        string withoutRetry, withRetry;
        await StartAsync(host);
        try
        {
            var client = host.Services.GetRequiredService<IBackgroundJobClient>();
            withoutRetry = client.Enqueue<ActivationFailureJob>(job => job.Run());
            withRetry = client.Enqueue<RetriedActivationFailureJob>(job => job.Run());
            await Until(() => State(withoutRetry) == "Failed");
            await Until(() => State(withRetry) == "Scheduled"); // Hangfire's default retry, with its reason text
        }
        finally
        {
            await StopAsync(host);
        }

        // Exactly one Failed state: no raw "traversed" state stored before a sanitized one.
        var failed = _db.Single($"SELECT data::text FROM hangfire.state WHERE jobid = {withoutRetry} AND name = 'Failed'");
        Assert.Contains(typeof(WorkerJobFailedException).FullName!, failed, StringComparison.Ordinal);
        Assert.Contains("System.InvalidOperationException", failed, StringComparison.Ordinal);
        var retryReason = _db.Single($"SELECT coalesce(reason, '') FROM hangfire.state WHERE jobid = {withRetry} AND name = 'Scheduled'");
        Assert.Contains("The job failed (", retryReason, StringComparison.Ordinal);
        AssertNoSecret(HangfireText(), SensitiveFailure.Secrets);
        Assert.All(logs.Entries, entry => AssertNoSecret(entry.Text, SensitiveFailure.Secrets));
    }

    // ------------------------------------------------------------------ abandoned jobs and overlapping cycles

    [Fact]
    public async Task AnAbandonedJob_IsRunAgainAfterTheInvisibilityTimeout_AndItsExpiredClaimIsTakenOver()
    {
        Reset();
        var account = await TestAccounts.CreateAsync(factory);
        var (messageId, _) = await IssueAndEnqueueAsync(account.Id);

        // A crashed Worker: its cycle had claimed the message (the lease has run out) and its Hangfire worker had fetched
        // the job (never acknowledged). A second job was fetched only 5 minutes ago: still invisible.
        _db.Execute(
            $"UPDATE notification.outbox_messages SET status = 'Claimed', claim_id = '{Guid.NewGuid()}', attempts = 1, " +
            $"lease_until = clock_timestamp() - interval '1 second' WHERE id = '{messageId}'");
        HangfireTestLogging.Discard();
        var storage = WorkerStorage();
        var client = new BackgroundJobClient(storage);
        var abandoned = client.Enqueue<OutboxDispatchJob>(job => job.RunAsync(CancellationToken.None));
        var recent = client.Enqueue<OutboxDispatchJob>(job => job.RunAsync(CancellationToken.None));
        _db.Execute($"UPDATE hangfire.jobqueue SET fetchedat = now() - interval '31 minutes' WHERE jobid = {abandoned}");
        _db.Execute($"UPDATE hangfire.jobqueue SET fetchedat = now() - interval '5 minutes' WHERE jobid = {recent}");

        var emails = new GatedEmailSender();
        using var host = BuildWorker(services => services.AddSingleton<IEmailSender>(emails));
        await StartAsync(host);
        try
        {
            await Until(() => State(abandoned) == "Succeeded");
            await Until(() => _db.Single($"SELECT status FROM notification.outbox_messages WHERE id = '{messageId}'") == "Sent");
            await Task.Delay(TimeSpan.FromSeconds(20)); // more than a queue poll (15 s)
            Assert.Equal("Enqueued", State(recent)); // fetched 5 minutes ago: not visible again before 30 minutes
        }
        finally
        {
            await StopAsync(host);
        }

        Assert.Equal(account.Email, Assert.Single(emails.Messages).ToAddress); // taken over once, sent once
    }

    [Fact]
    public async Task OverlappingCycles_InTwoWorkerHosts_NeverProcessTheSameMessage()
    {
        Reset();
        var first = await TestAccounts.CreateAsync(factory);
        var second = await TestAccounts.CreateAsync(factory);
        var (firstMessage, _) = await IssueAndEnqueueAsync(first.Id);
        var (secondMessage, _) = await IssueAndEnqueueAsync(second.Id);
        var calls = new ConcurrentQueue<string>();
        var firstSending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var emails = new GatedEmailSender
        {
            Behavior = async (message, _) =>
            {
                calls.Enqueue(message.ToAddress);
                if (message.ToAddress == first.Email)
                {
                    firstSending.TrySetResult();
                    await releaseFirst.Task;
                }
            },
        };

        // Determinism (found in the S4b-1 remediation run): the hosts register the minutely recurring job, and an
        // occurrence fired at a minute boundary can claim the first message itself. Start well inside a minute, remove
        // the recurring job once both servers run, and enqueue the two cycles explicitly; exactly two jobs may exist.
        if (DateTime.UtcNow.Second >= 45)
        {
            await Task.Delay(TimeSpan.FromSeconds(62 - DateTime.UtcNow.Second));
        }

        using var hostA = BuildWorker(services => services.AddSingleton<IEmailSender>(emails));
        using var hostB = BuildWorker(services => services.AddSingleton<IEmailSender>(emails));
        await StartAsync(hostA);
        await StartAsync(hostB);
        try
        {
            await Until(() => _db.Single("SELECT count(*) FROM hangfire.server") == "2");
            hostA.Services.GetRequiredService<IRecurringJobManager>().RemoveIfExists(WorkerHangfire.OutboxDispatchJobId);
            hostA.Services.GetRequiredService<IRecurringJobManager>().RemoveIfExists(WorkerHangfire.AssetObjectCleanupJobId); // OB-61: hourly
            Assert.Equal("0", _db.Single("SELECT count(*) FROM hangfire.job")); // no occurrence fired before the removal
            var client = hostA.Services.GetRequiredService<IBackgroundJobClient>();
            // Cycle 1 holds the first message in flight (its provider call is blocked). Cycle 2 overlaps it: the server
            // whose only worker is busy cannot fetch it, so the other host runs it.
            var jobs = new List<string> { client.Enqueue<OutboxDispatchJob>(job => job.RunAsync(CancellationToken.None)) };
            await firstSending.Task.WaitAsync(Wait);
            jobs.Add(client.Enqueue<OutboxDispatchJob>(job => job.RunAsync(CancellationToken.None)));

            await Until(() => _db.Single($"SELECT status FROM notification.outbox_messages WHERE id = '{secondMessage}'") == "Sent");
            Assert.Equal("Claimed", _db.Single($"SELECT status FROM notification.outbox_messages WHERE id = '{firstMessage}'"));
            releaseFirst.SetResult();
            await Until(() => _db.Single($"SELECT status FROM notification.outbox_messages WHERE id = '{firstMessage}'") == "Sent");
            foreach (var job in jobs)
            {
                await Until(() => State(job) == "Succeeded");
            }

            Assert.Equal("2", _db.Single("SELECT count(*) FROM hangfire.job")); // only the two cycles of this test ran
            var servers = jobs.Select(job => _db.Single(
                $"SELECT data->>'ServerId' FROM hangfire.state WHERE jobid = {job} AND name = 'Processing' ORDER BY id LIMIT 1")).ToList();
            Assert.NotEqual(servers[0], servers[1]); // the two cycles ran at the same time, on the two hosts
        }
        finally
        {
            releaseFirst.TrySetResult();
            await StopAsync(hostB);
            await StopAsync(hostA);
        }

        // Each message was handed to the provider exactly once.
        Assert.Equal(new[] { first.Email, second.Email }.Order(), calls.Order());
    }

    // ------------------------------------------------------------------ helpers

    private IHost BuildWorker(Action<IServiceCollection> configure, CapturingLogs? logs = null) =>
        TestWorkerHost.Build("Production", WorkerSettings(factory.WorkerConnectionString), configure, logs);

    private Dictionary<string, string?> WorkerSettings(string postgres) => new()
    {
        ["ConnectionStrings:Postgres"] = postgres,
        ["ConnectionStrings:Redis"] = factory.RedisConnectionString,
    };

    private static async Task StartAsync(IHost host)
    {
        using var timeout = new CancellationTokenSource(Wait);
        await host.StartAsync(timeout.Token);
    }

    private static async Task StopAsync(IHost host)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(160));
        await host.StopAsync(timeout.Token);
    }

    private static string Trigger(IHost host) =>
        ((IRecurringJobManagerV2)host.Services.GetRequiredService<IRecurringJobManager>()).TriggerJob(WorkerHangfire.OutboxDispatchJobId)
        ?? throw new InvalidOperationException("The recurring job was not triggered.");

    private string State(string jobId) => _db.Single($"SELECT coalesce(statename, '') FROM hangfire.job WHERE id = {jobId}");

    private Dictionary<string, string> Hash(string key) =>
        _db.Rows($"SELECT field, value FROM hangfire.hash WHERE key = '{key}'").ToDictionary(row => row[0], row => row[1]);

    /// <summary>Every text Hangfire stored: jobs, arguments, states, parameters, hashes, sets, lists and servers.</summary>
    private string HangfireText() => string.Join("\n", _db.Column("""
        SELECT invocationdata::text || ' ' || arguments::text FROM hangfire.job
        UNION ALL SELECT coalesce(reason, '') || ' ' || coalesce(data::text, '') FROM hangfire.state
        UNION ALL SELECT name || ' ' || coalesce(value, '') FROM hangfire.jobparameter
        UNION ALL SELECT key || ' ' || field || ' ' || coalesce(value, '') FROM hangfire.hash
        UNION ALL SELECT key || ' ' || value FROM hangfire.set
        UNION ALL SELECT key || ' ' || coalesce(value, '') FROM hangfire.list
        UNION ALL SELECT id || ' ' || coalesce(data::text, '') FROM hangfire.server
        """));

    private static void AssertNoSecret(string text, params string[] secrets)
    {
        foreach (var secret in secrets)
        {
            Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static Task Until(Func<bool> condition) => Until(condition, Wait);

    private static async Task Until(Func<bool> condition, TimeSpan wait)
    {
        var deadline = DateTime.UtcNow + wait;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The condition was not met in time.");
            await Task.Delay(250);
        }
    }

    /// <summary>Clears Hangfire's data (never its schema) and the outbox, as the test superuser.</summary>
    private void Reset() => _db.Execute("""
        TRUNCATE hangfire.job, hangfire.jobqueue, hangfire.jobparameter, hangfire.state, hangfire.hash, hangfire.set,
                 hangfire.list, hangfire.counter, hangfire.aggregatedcounter, hangfire.server, hangfire.lock CASCADE;
        DELETE FROM notification.outbox_messages;
        """);

    /// <summary>Hangfire storage exactly as the Worker configures it, connected as lp_worker.</summary>
    private PostgreSqlStorage WorkerStorage()
    {
        var options = new PostgreSqlStorageOptions { SchemaName = HangfireSchema.Name, PrepareSchemaIfNecessary = false };
        return new PostgreSqlStorage(new NpgsqlConnectionFactory(factory.WorkerConnectionString, options), options);
    }

    /// <summary>Runs the storage's maintenance components (expiry, counter aggregation) once, as lp_worker.</summary>
    private async Task RunStorageComponentsAsLpWorkerAsync()
    {
        HangfireTestLogging.Discard();
#pragma warning disable CS0618 // GetComponents is how Hangfire.PostgreSql 1.20.13 exposes its maintenance processes
        var components = WorkerStorage().GetComponents().ToList();
#pragma warning restore CS0618
        Assert.Contains(components, component => component.GetType().Name == "ExpirationManager");
        Assert.Contains(components, component => component.GetType().Name == "CountersAggregator");
        foreach (var component in components)
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await Task.Run(() => component.Execute(stop.Token)); // one pass, then it waits for its interval until cancelled
        }
    }

    /// <summary>A fresh migrated database of the same container with the roles provisioned and the schema installed.</summary>
    private string InstalledDatabase(out string name)
    {
        name = "hf_" + Guid.NewGuid().ToString("N")[..12];
        HangfireScripts.CreateDatabase(factory.PostgresConnectionString, name);
        var connectionString = HangfireScripts.ForDatabase(factory.PostgresConnectionString, name);
        var user = new Npgsql.NpgsqlConnectionStringBuilder(factory.PostgresConnectionString).Username!;
        ContainersApiFactory.MigrateAsync(connectionString).GetAwaiter().GetResult();
        HangfireScripts.ProvisionAndInstallAsync(factory.PostgresContainer, name, user).GetAwaiter().GetResult();
        return connectionString;
    }

    private async Task<(Guid Id, string Token)> IssueAndEnqueueAsync(Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IAccountTokenStore>();
        var outbox = scope.ServiceProvider.GetRequiredService<INotificationOutbox>();
        var token = await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(async ct =>
        {
            var issued = await tokens.IssueAsync(userId, AccountTokenPurpose.PasswordReset, ct);
            await outbox.EnqueueAccountTokenEmailAsync(new AccountTokenEmail(OutboxMessageKind.PasswordReset, userId, issued.Value, issued.ExpiresAt), ct);
            return issued.Value;
        });
        var id = Guid.Parse(_db.Single(
            $"SELECT id::text FROM notification.outbox_messages WHERE recipient_user_id = '{userId}' AND status = 'Pending'"));
        return (id, token);
    }

    private static MeterListener LastSuccessListener(IHost host, List<double> values)
    {
        var meterFactory = host.Services.GetRequiredService<IMeterFactory>();
        var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Name == "learning_platform.outbox.dispatch.last_success.age" && ReferenceEquals(instrument.Meter.Scope, meterFactory))
                {
                    l.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<double>((_, value, tags, _) =>
        {
            Assert.Equal(0, tags.Length); // no tags at all
            lock (values)
            {
                values.Add(value);
            }
        });
        listener.Start();
        return listener;
    }

    /// <summary>
    /// The Worker executable built with these tests (review finding L6). The build-only project reference builds it in
    /// the same configuration; <see cref="AssertCurrentWorkerBuild"/> then proves it is not stale.
    /// </summary>
    private static string FindWorkerAssembly()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var bin = Path.Combine(directory.FullName, "src", "LearningPlatform.Worker", "bin");
            if (Directory.Exists(bin))
            {
                var configuration = AppContext.BaseDirectory.Contains($"{Path.DirectorySeparatorChar}Release{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                    ? "Release" : "Debug";
                var path = Path.Combine(bin, configuration, "net10.0", "LearningPlatform.Worker.dll");
                Assert.True(File.Exists(path), $"Build the solution first: {path} is missing.");
                AssertCurrentWorkerBuild(path, Path.Combine(directory.FullName, "src", "LearningPlatform.Worker"));
                return path;
            }
        }

        throw new InvalidOperationException("The Worker project was not found above the test output.");
    }

    /// <summary>
    /// A stale Worker binary fails here: the Infrastructure and Application assemblies next to it must be the very builds
    /// these tests run (same module version id; builds are deterministic), and the Worker assembly must be newer than
    /// every source file of the Worker project.
    /// </summary>
    private static void AssertCurrentWorkerBuild(string workerAssembly, string workerProjectDirectory)
    {
        var output = Path.GetDirectoryName(workerAssembly)!;
        foreach (var tested in new[] { typeof(WorkerHost).Assembly, typeof(IAccountTokenStore).Assembly })
        {
            var copy = Path.Combine(output, Path.GetFileName(tested.Location));
            Assert.True(
                ModuleVersionId(copy) == tested.ManifestModule.ModuleVersionId,
                $"Stale Worker build: {Path.GetFileName(copy)} next to the Worker is not the build these tests run. Rebuild the solution.");
        }

        var built = File.GetLastWriteTimeUtc(workerAssembly);
        var newer = Directory.EnumerateFiles(workerProjectDirectory, "*.*", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                           && !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                           && (file.EndsWith(".cs", StringComparison.Ordinal) || file.EndsWith(".csproj", StringComparison.Ordinal)))
            .Where(file => File.GetLastWriteTimeUtc(file) > built)
            .ToList();
        Assert.True(newer.Count == 0, $"Stale Worker build: newer sources {string.Join(", ", newer.Select(Path.GetFileName))}. Rebuild the solution.");
    }

    private static Guid ModuleVersionId(string assemblyPath)
    {
        using var stream = File.OpenRead(assemblyPath);
        using var pe = new System.Reflection.PortableExecutable.PEReader(stream);
        var metadata = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
        return metadata.GetGuid(metadata.GetModuleDefinition().Mvid);
    }

    [Fact]
    public void TheWorkerExecutableUnderTest_IsTheCurrentBuild()
    {
        var worker = FindWorkerAssembly(); // asserts freshness

        Assert.EndsWith("LearningPlatform.Worker.dll", worker, StringComparison.Ordinal);
        Assert.Throws<Xunit.Sdk.TrueException>(() => AssertCurrentWorkerBuild(worker, WorkerSourcesNewerThan(worker)));
    }

    /// <summary>A disposable copy of the Worker's sources with one file touched after the build: the check must reject it.</summary>
    private static string WorkerSourcesNewerThan(string workerAssembly)
    {
        var directory = Directory.CreateTempSubdirectory("s4b1-stale-worker-").FullName;
        var source = Path.Combine(directory, "Program.cs");
        File.WriteAllText(source, "// touched after the build");
        File.SetLastWriteTimeUtc(source, File.GetLastWriteTimeUtc(workerAssembly).AddMinutes(1));
        return directory;
    }

    /// <summary>Fails every outbox statement with a message full of secret-looking text (never stored or logged).</summary>
    private sealed class SensitiveFailure : DbCommandInterceptor
    {
        public static readonly string[] Secrets = ["Host=secret-db.internal", "Password=hunter2-sensitive", "student@example.test", "token=abc123"];

        public volatile bool Enabled;

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Check(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Check(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        private void Check(DbCommand command)
        {
            if (Enabled && command.CommandText.Contains("notification.outbox_messages", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(string.Join("; ", Secrets));
            }
        }
    }
}

/// <summary>L5: a dependency whose registration throws a message full of secret-looking text (see the activation test).</summary>
public sealed class ActivationFailureDependency;

/// <summary>A job that cannot be activated (its dependency throws), without retries.</summary>
public sealed class ActivationFailureJob(ActivationFailureDependency dependency)
{
    [AutomaticRetry(Attempts = 0)]
    public void Run() => GC.KeepAlive(dependency);
}

/// <summary>The same, with Hangfire's default retries (the retry's reason text must not carry the message either).</summary>
public sealed class RetriedActivationFailureJob(ActivationFailureDependency dependency)
{
    public void Run() => GC.KeepAlive(dependency);
}

/// <summary>A test-only job that ignores cancellation until released, recording when its token was cancelled.</summary>
public sealed class StubbornTestJob
{
    public static TaskCompletionSource Started { get; private set; } = new();

    public static TaskCompletionSource Release { get; private set; } = new();

    public static Stopwatch? StopRequestedAt { get; set; }

    public static TimeSpan? CancelledAfter { get; private set; }

    public static void Reset()
    {
        Started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        StopRequestedAt = null;
        CancelledAfter = null;
    }

    [AutomaticRetry(Attempts = 0)]
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        cancellationToken.Register(() => CancelledAfter = StopRequestedAt?.Elapsed);
        Started.TrySetResult();
        await Release.Task; // ignores the token on purpose
    }
}
