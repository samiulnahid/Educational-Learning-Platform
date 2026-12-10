using LearningPlatform.Application;
using LearningPlatform.Infrastructure.Notification;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LearningPlatform.Infrastructure.Hosting;

/// <summary>
/// The Worker host's composition (G1 S4a), in one place so that <c>LearningPlatform.Worker/Program.cs</c> and the
/// integration tests build the same host: Program.cs adds only Serilog and the three system-actor registrations.
/// <list type="bullet">
/// <item>The service provider is validated on build (<c>ValidateOnBuild</c>, <c>ValidateScopes</c>) in every
/// environment, not only Development.</item>
/// <item>The shutdown timeout is fixed at <see cref="ShutdownTimeout"/> (2 minutes 30 seconds): more than the
/// dispatcher's provider wait plus its result write (60 s + 30 s), so a shutdown during a send still records the outcome
/// (backend-architecture.md §8.1.10). The container's stop grace period must be at least as long (Deployment
/// Readiness).</item>
/// <item>Data Protection never generates keys in the Worker (G1-9): only the API does. With no valid default key (an
/// empty ring, only expired keys, only revoked keys, or keys whose certificate is not configured) the Worker cannot
/// protect anything and its key-ring readiness check fails; it creates no replacement key. With an empty ring, dispatch
/// stops at the first message as <c>KeyRingUnavailable</c> (no attempt consumed, no payload purged) until the API has
/// created a usable key.</item>
/// <item>Readiness checks (tag <see cref="DependencyInjection.ReadyHealthCheckTag"/>) for PostgreSQL (with the clock-skew
/// measurement), Redis and the key ring. No transport exposes them yet (an owner decision; G1-16 is not complete).</item>
/// <item><see cref="OutboxDispatchCycleRunner"/>: one DI scope per dispatch cycle.</item>
/// <item>G1 S4b-1: Hangfire (<see cref="WorkerHangfire"/>): the schema startup gate, the recurring outbox dispatch job
/// every minute and the Hangfire server, plus a fourth readiness check for the Hangfire schema.</item>
/// <item>OB-61: the hourly asset object cleanup job (<see cref="AssetObjectCleanupJob"/>), registered with the dispatch job.
/// It uses the configured file store; with storage unconfigured its deletes fail and are recorded, nothing else.</item>
/// </list>
/// </summary>
public static class WorkerHost
{
    /// <summary>The Worker's fixed shutdown timeout (owner decision for G1 S4a: exactly 150 seconds).</summary>
    public static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(150);

    public static IHostApplicationBuilder AddLearningPlatformWorker(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ConfigureContainer(new DefaultServiceProviderFactory(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }));

        // Registered after the host's own defaults, so it overrides any configured value. Hosted services start one
        // after the other, in registration order (G1 S4b-1, review finding I2): the Hangfire schema gate must complete
        // before the recurring-job registration and the Hangfire server start, whatever the configuration says.
        builder.Services.Configure<HostOptions>(options =>
        {
            options.ShutdownTimeout = ShutdownTimeout;
            options.ServicesStartConcurrently = false;
            options.ServicesStopConcurrently = false;
        });

        builder.Services
            .AddApplication()
            .AddInfrastructure(builder.Configuration);

        // G1 finding N1: the Worker only reads the localization settings (the API seeds the default language), so its
        // refresh works with SELECT-only grants, and a failed refresh logs the exception types only.
        builder.Services.UseReadOnlyLocalizationRefresh();

        // G1 S4b-1, review finding L5: EF Core's own error events log the raw provider exception and name the database
        // and server ("An error occurred using the connection to database '...' on server '...'"). The Worker does not
        // emit them; the failing operation's caller logs the sanitized summary instead (the dispatch job, the readiness
        // checks). The API's EF Core logging is unchanged.
        builder.Services.ConfigureDbContext<AppDbContext>(options => options.ConfigureWarnings(warnings => warnings.Ignore(
            RelationalEventId.ConnectionError,
            RelationalEventId.CommandError,
            RelationalEventId.TransactionError,
            CoreEventId.SaveChangesFailed,
            CoreEventId.QueryIterationFailed)));

        // The Worker reads the shared key ring (same application name and certificates as the API) but never adds to it.
        builder.Services.AddDataProtection().DisableAutomaticKeyGeneration();

        builder.Services.AddHealthChecks().AddWorkerReadinessChecks();
        builder.Services.AddSingleton<OutboxDispatchCycleRunner>();
        builder.Services.AddWorkerHangfire(builder.Configuration);
        return builder;
    }
}
