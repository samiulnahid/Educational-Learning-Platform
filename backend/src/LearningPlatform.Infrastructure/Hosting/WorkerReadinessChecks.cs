using LearningPlatform.Infrastructure.Caching;
using LearningPlatform.Infrastructure.Notification;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace LearningPlatform.Infrastructure.Hosting;

/// <summary>
/// The Worker's readiness checks (G1 S4a), tagged <see cref="DependencyInjection.ReadyHealthCheckTag"/>. Every result
/// carries a fixed description and never an exception, so neither a report nor the health-check log can carry a
/// connection string, a server message or other exception detail. No transport exposes them yet (an owner decision).
/// </summary>
public static class WorkerReadinessChecks
{
    public const string Postgres = "postgres";
    public const string Redis = "redis";
    public const string KeyRing = "data_protection_key_ring";

    /// <summary>G1 S4b-1: the Hangfire schema is exactly the version and fingerprint the Worker requires.</summary>
    public const string HangfireSchemaCheck = "hangfire_schema";

    /// <summary>The PostgreSQL check's data key: the application clock minus PostgreSQL's, in seconds (no threshold).</summary>
    public const string ClockSkewSeconds = "clock_skew_seconds";

    internal static IHealthChecksBuilder AddWorkerReadinessChecks(this IHealthChecksBuilder builder)
    {
        string[] tags = [DependencyInjection.ReadyHealthCheckTag];
        return builder
            .AddCheck<PostgresReadinessCheck>(Postgres, tags: tags)
            .Add(new HealthCheckRegistration(
                Redis,
                services => new DetailFreeHealthCheck(() => ActivatorUtilities.CreateInstance<RedisHealthCheck>(services), "Redis is not reachable."),
                failureStatus: null,
                tags: tags))
            .AddCheck<DataProtectionKeyRingReadinessCheck>(KeyRing, tags: tags)
            .AddCheck<HangfireSchemaReadinessCheck>(HangfireSchemaCheck, tags: tags);
    }
}

/// <summary>
/// PostgreSQL answers <c>SELECT clock_timestamp()</c>. The result also reports the clock skew (the application clock at
/// the midpoint of the query minus PostgreSQL's) as data: a measurement only. The skew never changes the status; its
/// threshold is an owner decision. Leases use the database clock anyway (R-1).
/// </summary>
internal sealed class PostgresReadinessCheck(AppDbContext db, TimeProvider timeProvider) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        // The raw connection, not an EF query: nothing is translated, tracked or logged by EF for this probe.
        var connection = db.Database.GetDbConnection();
        try
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT clock_timestamp()";
            var before = timeProvider.GetUtcNow();
            var value = await command.ExecuteScalarAsync(cancellationToken);
            var after = timeProvider.GetUtcNow();
            var database = value switch
            {
                DateTime dateTime => new DateTimeOffset(DateTime.SpecifyKind(dateTime, DateTimeKind.Utc)),
                DateTimeOffset dateTimeOffset => dateTimeOffset,
                _ => throw new InvalidOperationException("Unexpected clock_timestamp() type."),
            };
            var skew = before + ((after - before) / 2) - database;
            return HealthCheckResult.Healthy(
                "PostgreSQL answered.",
                new Dictionary<string, object> { [WorkerReadinessChecks.ClockSkewSeconds] = skew.TotalSeconds });
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, "PostgreSQL is not reachable.");
        }
        finally
        {
            await connection.CloseAsync();
        }
    }
}

/// <summary>
/// The key ring can protect and unprotect under the approved probe purpose (backend-architecture.md §8.1.9), with a
/// fixed non-secret value. It never creates, changes or deletes a key. It fails closed whenever Data Protection has no
/// valid default key and, the Worker's automatic key generation being disabled, cannot create one: an empty ring and an
/// expired-only ring are both Unhealthy (tested; on .NET 10 no expired key is used as a fallback for protecting), as are,
/// by the same rule, a ring of revoked keys only, keys whose certificate is not configured, or an unreadable key store
/// (not separately tested here). An expired-only ring therefore means the API has not rotated keys; only the API creates
/// a new one.
/// </summary>
internal sealed class DataProtectionKeyRingReadinessCheck(IDataProtectionProvider dataProtection) : IHealthCheck
{
    private static readonly byte[] ProbeValue = "LearningPlatform Worker key-ring readiness"u8.ToArray();

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var protector = dataProtection.CreateProtector(DataProtectionAccountTokenPayloadProtector.ProbePurpose);
            var roundTrip = protector.Unprotect(protector.Protect(ProbeValue));
            if (roundTrip.AsSpan().SequenceEqual(ProbeValue))
            {
                return Task.FromResult(HealthCheckResult.Healthy("The Data Protection key ring is usable."));
            }
        }
        catch (Exception)
        {
            // Classified below without detail.
        }

        return Task.FromResult(new HealthCheckResult(context.Registration.FailureStatus, "The Data Protection key ring is not usable."));
    }
}

/// <summary>
/// Runs an existing check (here <see cref="RedisHealthCheck"/>, unchanged for the API) and drops any exception from its
/// result; a check that throws (or cannot be created) becomes <paramref name="failureDescription"/>.
/// </summary>
internal sealed class DetailFreeHealthCheck(Func<IHealthCheck> createInner, string failureDescription) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await createInner().CheckHealthAsync(context, cancellationToken);
            return new HealthCheckResult(result.Status, result.Description, exception: null, data: result.Data);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, failureDescription);
        }
    }
}

/// <summary>
/// G1 S4b-1: the Hangfire schema still matches <see cref="HangfireSchema.ExpectedVersion"/> and its fingerprint (the same
/// read as the startup gate, <see cref="HangfireSchemaStartupGate"/>). Fixed descriptions, no exception, no data: a schema
/// changed or removed after startup, or an unreachable database, makes readiness Unhealthy.
/// </summary>
internal sealed class HangfireSchemaReadinessCheck(IConfiguration configuration) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var connectionString = configuration.GetConnectionString(DependencyInjection.PostgresConnectionStringName)
                ?? throw new InvalidOperationException("No connection string.");
            var state = await HangfireSchema.ReadAsync(connectionString, cancellationToken);
            return state.Matches
                ? HealthCheckResult.Healthy($"The Hangfire schema is version {HangfireSchema.ExpectedVersion}.")
                : new HealthCheckResult(context.Registration.FailureStatus, "The Hangfire schema does not match the required version.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, "The Hangfire schema could not be verified.");
        }
    }
}
