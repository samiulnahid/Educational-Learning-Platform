using LearningPlatform.Application;
using LearningPlatform.Infrastructure.Notification;
using Microsoft.AspNetCore.DataProtection;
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
/// <item><see cref="OutboxDispatchCycleRunner"/>: one DI scope per dispatch cycle. Nothing schedules it yet (S4b).</item>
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

        // Registered after the host's own defaults, so it overrides any configured shutdown timeout.
        builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = ShutdownTimeout);

        builder.Services
            .AddApplication()
            .AddInfrastructure(builder.Configuration);

        // The Worker reads the shared key ring (same application name and certificates as the API) but never adds to it.
        builder.Services.AddDataProtection().DisableAutomaticKeyGeneration();

        builder.Services.AddHealthChecks().AddWorkerReadinessChecks();
        builder.Services.AddSingleton<OutboxDispatchCycleRunner>();
        return builder;
    }
}
