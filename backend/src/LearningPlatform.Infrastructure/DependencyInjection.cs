using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Infrastructure.Caching;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.Infrastructure.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace LearningPlatform.Infrastructure;

public static class DependencyInjection
{
    public const string PostgresConnectionStringName = "Postgres";
    public const string RedisConnectionStringName = "Redis";
    public const string ReadyHealthCheckTag = "ready";

    /// <summary>
    /// Registers persistence, Redis and other infrastructure services.
    /// Requires <c>ConnectionStrings:Postgres</c> and <c>ConnectionStrings:Redis</c>
    /// (env vars <c>ConnectionStrings__Postgres</c> / <c>ConnectionStrings__Redis</c> or user-secrets).
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = GetRequiredConnectionString(configuration, PostgresConnectionStringName);
        var redisConnectionString = GetRequiredConnectionString(configuration, RedisConnectionStringName);

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<AuditableEntityInterceptor>();

        services.AddDbContext<AppDbContext>((serviceProvider, options) =>
        {
            options
                .UseNpgsql(connectionString, npgsql =>
                    npgsql.MigrationsHistoryTable("__ef_migrations_history", "public"))
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(serviceProvider.GetRequiredService<AuditableEntityInterceptor>());
        });

        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        services.AddRedis(redisConnectionString);

        return services;
    }

    /// <summary>
    /// Adds readiness checks for infrastructure dependencies (tagged <see cref="ReadyHealthCheckTag"/>).
    /// </summary>
    public static IHealthChecksBuilder AddInfrastructureHealthChecks(this IHealthChecksBuilder builder)
    {
        return builder
            .AddDbContextCheck<AppDbContext>("postgres", tags: [ReadyHealthCheckTag])
            .AddCheck<RedisHealthCheck>("redis", tags: [ReadyHealthCheckTag]);
    }

    /// <summary>
    /// One shared <see cref="IConnectionMultiplexer"/> per process, as StackExchange.Redis recommends.
    /// It is created on first use and, with <c>AbortOnConnectFail = false</c>, never blocks startup:
    /// it keeps reconnecting in the background while <c>/health/ready</c> reports Redis as unhealthy.
    /// </summary>
    private static void AddRedis(this IServiceCollection services, string connectionString)
    {
        var options = ConfigurationOptions.Parse(connectionString);
        options.AbortOnConnectFail = false;

        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(options));
    }

    private static string GetRequiredConnectionString(IConfiguration configuration, string name)
    {
        var connectionString = configuration.GetConnectionString(name);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string '{name}' is not configured. " +
                $"Set ConnectionStrings__{name} as an environment variable or with 'dotnet user-secrets'.");
        }

        return connectionString;
    }
}
