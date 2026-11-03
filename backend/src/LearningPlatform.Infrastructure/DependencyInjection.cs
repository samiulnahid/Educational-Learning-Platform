using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.Infrastructure.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.Infrastructure;

public static class DependencyInjection
{
    public const string PostgresConnectionStringName = "Postgres";
    public const string ReadyHealthCheckTag = "ready";

    /// <summary>
    /// Registers persistence and other infrastructure services.
    /// Requires <c>ConnectionStrings:Postgres</c> (env var <c>ConnectionStrings__Postgres</c> or user-secrets).
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(PostgresConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string '{PostgresConnectionStringName}' is not configured. " +
                "Set ConnectionStrings__Postgres as an environment variable or with 'dotnet user-secrets'.");
        }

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

        return services;
    }

    /// <summary>
    /// Adds readiness checks for infrastructure dependencies (tagged <see cref="ReadyHealthCheckTag"/>).
    /// </summary>
    public static IHealthChecksBuilder AddInfrastructureHealthChecks(this IHealthChecksBuilder builder)
    {
        return builder.AddDbContextCheck<AppDbContext>("postgres", tags: [ReadyHealthCheckTag]);
    }
}
