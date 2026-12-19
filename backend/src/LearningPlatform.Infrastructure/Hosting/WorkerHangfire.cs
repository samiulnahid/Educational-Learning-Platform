using Hangfire;
using Hangfire.PostgreSql;
using Hangfire.PostgreSql.Factories;
using Hangfire.Client;
using Hangfire.Common;
using Hangfire.Server;
using Hangfire.States;
using Microsoft.Extensions.DependencyInjection.Extensions;
using LearningPlatform.Infrastructure.Notification;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using LearningPlatform.Infrastructure.Video;

namespace LearningPlatform.Infrastructure.Hosting;

/// <summary>
/// The Worker's Hangfire composition (G1 S4b-1; G1-12, G1-13, G1-14, G1-18, owner decisions of 2026-12-04). Called only
/// by <see cref="WorkerHost.AddLearningPlatformWorker"/>, so <c>LearningPlatform.Worker/Program.cs</c> and the integration
/// tests build exactly this composition; the API never calls it and registers no Hangfire service (tested). Hangfire
/// types are used only in this namespace (an architecture test enforces it).
/// <list type="bullet">
/// <item>Hosted services, started in this order: <see cref="HangfireSchemaStartupGate"/> (refuses to start unless the
/// schema is exactly version 23 with the expected fingerprint), the recurring-job registration, then the Hangfire server.
/// </item>
/// <item>Storage: PostgreSQL schema <c>hangfire</c>, <c>PrepareSchemaIfNecessary = false</c>: the Worker never creates or
/// changes it. Other storage options keep the package defaults (among them the 30-minute invisibility timeout, D-9).</item>
/// <item>Recurring jobs (UTC), none retried automatically; overlapping runs are made safe by database claims and
/// leases, not by <c>DisableConcurrentExecution</c>: <see cref="OutboxDispatchJobId"/> every minute, (OB-61)
/// <see cref="AssetObjectCleanupJobId"/> every hour, which deletes untracked-for content objects within fixed limits
/// (<see cref="AssetObjectCleanupJob"/>), and (L3.2a B2) <see cref="VideoStatusSyncJobId"/> every minute, only when
/// <c>Video:Provider</c> is Cloudflare Stream (D1; otherwise it is removed if an earlier configuration registered it),
/// which synchronizes at most 10 pending videos within 40 seconds (<see cref="VideoStatusSyncJob"/>).</item>
/// <item>Server: one worker (D-5) and a 120-second <c>ShutdownTimeout</c>; the host's own limit stays 150 seconds.</item>
/// <item>No dashboard, no client in the API, no job arguments beyond a cancellation token.</item>
/// <item>Diagnostics (D-6, review finding L5): Hangfire logs through <see cref="SanitizingHangfireLogProvider"/> and every
/// job runs through <see cref="SanitizingJobPerformer"/>, so neither Hangfire's logs nor its storage hold a raw exception
/// message.</item>
/// </list>
/// </summary>
public static class WorkerHangfire
{
    public const string OutboxDispatchJobId = "notification-outbox-dispatch";

    /// <summary>OB-61: the hourly cleanup of tracked content objects nothing references.</summary>
    public const string AssetObjectCleanupJobId = "content-asset-object-cleanup";

    /// <summary>L3.2a B2: the minute video status synchronization (Cloudflare Stream only, D1).</summary>
    public const string VideoStatusSyncJobId = "content-video-status-sync";

    /// <summary>The Hangfire server's shutdown timeout (owner decision): within the host's <see cref="WorkerHost.ShutdownTimeout"/>.</summary>
    public static readonly TimeSpan ServerShutdownTimeout = TimeSpan.FromSeconds(120);

    /// <summary>Hangfire workers per Worker process (owner decision D-5). The replica count is a deployment decision.</summary>
    public const int WorkerCount = 1;

    internal static IServiceCollection AddWorkerHangfire(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(DependencyInjection.PostgresConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string '{DependencyInjection.PostgresConnectionStringName}' is not configured.");
        }

        // First: nothing of Hangfire starts unless the schema is the one this Worker was built for.
        services.AddHostedService(provider => new HangfireSchemaStartupGate(
            connectionString, provider.GetRequiredService<ILogger<HangfireSchemaStartupGate>>()));

        services.AddSingleton<WorkerJobActivator>();
        services.AddHangfire((provider, config) =>
        {
            // L5: Hangfire's own logs keep their messages but never a raw exception.
            config.UseLogProvider(new SanitizingHangfireLogProvider(provider.GetRequiredService<ILoggerFactory>()));
            config
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UseActivator(provider.GetRequiredService<WorkerJobActivator>())
            .UseStorage(WorkerPostgreSqlStorage.Create(connectionString));
        });

        // L5: no Failed state or retry reason ever holds a raw exception (SanitizingJobPerformer). Hangfire.NetCore's server
        // takes its performer from DI only when the job factory and the state changer are registered too (otherwise it
        // silently builds its own; found in the remediation run), so all three are registered, built exactly as
        // Hangfire's server builds its defaults: the filter provider and activator Hangfire registers, the default task
        // scheduler.
        services.TryAddSingleton<IBackgroundJobFactory>(provider => new BackgroundJobFactory(provider.GetRequiredService<IJobFilterProvider>()));
        services.TryAddSingleton<IBackgroundJobStateChanger>(provider => new BackgroundJobStateChanger(provider.GetRequiredService<IJobFilterProvider>()));
        services.Replace(ServiceDescriptor.Singleton<IBackgroundJobPerformer>(provider => new SanitizingJobPerformer(
            new BackgroundJobPerformer(
                provider.GetRequiredService<IJobFilterProvider>(), provider.GetRequiredService<JobActivator>(), TaskScheduler.Default))));

        services.AddScoped<OutboxDispatchJob>();
        services.AddScoped<AssetObjectCleanupJob>();
        services.AddScoped<VideoStatusSyncJob>();

        // Registered before the server: the recurring job exists before the server's schedulers start.
        services.AddHostedService<RecurringJobRegistration>();
        services.AddHangfireServer(options =>
        {
            options.WorkerCount = WorkerCount;
            options.ShutdownTimeout = ServerShutdownTimeout;
        });
        return services;
    }

    /// <summary>
    /// Adds or updates the recurring jobs (the video status synchronization only for Cloudflare Stream, D1; otherwise
    /// removed, so a job registered under an earlier configuration never runs); a database failure stops startup with
    /// a detail-free exception.
    /// </summary>
    private sealed class RecurringJobRegistration(
        IRecurringJobManager recurringJobs, IOptions<VideoOptions> video, ILogger<RecurringJobRegistration> logger)
        : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            try
            {
                recurringJobs.AddOrUpdate<OutboxDispatchJob>(
                    OutboxDispatchJobId,
                    job => job.RunAsync(CancellationToken.None),
                    Cron.Minutely(),
                    new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
                recurringJobs.AddOrUpdate<AssetObjectCleanupJob>(
                    AssetObjectCleanupJobId,
                    job => job.RunAsync(CancellationToken.None),
                    Cron.Hourly(),
                    new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
                if (VideoStatusSyncJob.IsEnabled(video.Value))
                {
                    recurringJobs.AddOrUpdate<VideoStatusSyncJob>(
                        VideoStatusSyncJobId,
                        job => job.RunAsync(CancellationToken.None),
                        Cron.Minutely(),
                        new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
                }
                else
                {
                    recurringJobs.RemoveIfExists(VideoStatusSyncJobId);
                }
            }
            catch (Exception exception)
            {
                logger.LogCritical(
                    "Worker startup refused: the recurring jobs could not be registered ({ExceptionType}).",
                    exception.GetType().FullName);
                throw new WorkerStartupRefusedException("The recurring jobs could not be registered.");
            }

            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}

/// <summary>
/// The Worker's startup gate (G1-14, owner decisions D-8 and the second startup gate): before any Hangfire component
/// starts, the schema must be exactly <see cref="HangfireSchema.ExpectedVersion"/> with the expected fingerprint. A
/// missing, older, newer or inconsistent schema, or a database that cannot be queried, stops startup with a fixed
/// message and no inner exception, so no connection detail reaches a log; <c>Program.cs</c> then exits with code 1.
/// </summary>
internal sealed class HangfireSchemaStartupGate(string connectionString, ILogger<HangfireSchemaStartupGate> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        HangfireSchemaState state;
        try
        {
            state = await HangfireSchema.ReadAsync(connectionString, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogCritical(
                "Worker startup refused: the Hangfire schema could not be verified ({ExceptionType}).", exception.GetType().FullName);
            throw new WorkerStartupRefusedException("The Hangfire schema could not be verified: PostgreSQL could not be queried.");
        }

        if (!state.Matches)
        {
            logger.LogCritical(
                "Worker startup refused: the Hangfire schema does not match (found {Found}; required version {Version}, " +
                "tables {Tables}, columns {Columns}, indexes {Indexes}). Run the reviewed installer before the Worker.",
                state.Describe(), HangfireSchema.ExpectedVersion, HangfireSchema.ExpectedTables, HangfireSchema.ExpectedColumns,
                HangfireSchema.ExpectedIndexes);
            throw new WorkerStartupRefusedException(
                $"The Hangfire schema does not match the required version {HangfireSchema.ExpectedVersion} and object fingerprint.");
        }

        logger.LogInformation("Hangfire schema verified: version {Version}.", HangfireSchema.ExpectedVersion);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>The Worker refused to start. Its message is fixed and it never carries an inner exception.</summary>
public sealed class WorkerStartupRefusedException(string message) : Exception(message);

/// <summary>
/// The recurring dispatch job: one outbox dispatch cycle (G1-12). The outbox owns retries (G1-3), so Hangfire never
/// retries (<c>Attempts = 0</c>) and the job carries no argument but the cancellation token Hangfire supplies.
/// <para>
/// Owner decision D-6: Hangfire stores only a sanitized failure. Any exception of the cycle is logged as its type only
/// (never its message, which could carry an address, a server message or SQL) and replaced by
/// <see cref="OutboxDispatchCycleFailedException"/>, whose fixed message and missing inner exception are all Hangfire's
/// Failed state records. A cancellation during shutdown is rethrown as a fresh <see cref="OperationCanceledException"/>
/// for the same reason. Failed jobs are kept (D-7): nothing deletes them automatically.
/// </para>
/// </summary>
public sealed class OutboxDispatchJob(OutboxDispatchCycleRunner runner, ILogger<OutboxDispatchJob> logger)
{
    [AutomaticRetry(Attempts = 0)]
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            var result = await runner.RunOnceAsync(cancellationToken);
            logger.LogDebug(
                "Outbox dispatch cycle ended ({Stop}): claimed {Claimed}, sent {Sent}, released {Released}.",
                result.Stop, result.Claimed, result.Sent, result.Released);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogError(
                "The outbox dispatch cycle failed ({ExceptionType}); its claims recover through their leases.",
                WorkerExceptionSummary.Describe(exception));
            throw new OutboxDispatchCycleFailedException();
        }
    }
}

/// <summary>A dispatch cycle failed. Fixed message, no inner exception: this is what Hangfire's Failed state stores.</summary>
public sealed class OutboxDispatchCycleFailedException()
    : Exception("The outbox dispatch cycle failed. Details are in the Worker log (exception type only).");

/// <summary>
/// Hangfire's PostgreSQL storage as the Worker configures it: schema <c>hangfire</c>, <c>PrepareSchemaIfNecessary =
/// false</c>, every other option at the package default. Its description is fixed (review finding L5): the package's
/// own renders the server host and database name, and Hangfire logs it when the server starts.
/// </summary>
internal sealed class WorkerPostgreSqlStorage(NpgsqlConnectionFactory connectionFactory, PostgreSqlStorageOptions options)
    : PostgreSqlStorage(connectionFactory, options)
{
    public static WorkerPostgreSqlStorage Create(string connectionString)
    {
        var options = new PostgreSqlStorageOptions { SchemaName = HangfireSchema.Name, PrepareSchemaIfNecessary = false };
        return new WorkerPostgreSqlStorage(new NpgsqlConnectionFactory(connectionString, options), options);
    }

    public override string ToString() => $"PostgreSQL storage (schema {HangfireSchema.Name})";
}

/// <summary>Resolves each job from its own DI scope, disposed when the job ends.</summary>
internal sealed class WorkerJobActivator(IServiceScopeFactory scopes) : JobActivator
{
    public override JobActivatorScope BeginScope(JobActivatorContext context) => new Scope(scopes.CreateScope());

    private sealed class Scope(IServiceScope scope) : JobActivatorScope
    {
        public override object Resolve(Type type) => ActivatorUtilities.GetServiceOrCreateInstance(scope.ServiceProvider, type);

        public override void DisposeScope() => scope.Dispose();
    }
}
