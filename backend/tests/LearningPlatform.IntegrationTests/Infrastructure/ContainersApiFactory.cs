using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.Infrastructure.Platform.Localization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>
/// Hosts the real API in memory against throwaway PostgreSQL and Redis containers started by
/// Testcontainers (requires a running Docker engine). The images match infrastructure/docker/compose.yaml.
/// The containers are started once per test class and removed afterwards. Migrations are applied
/// here, explicitly, the same way <c>npm run db:migrate</c> does it; the API never migrates itself.
/// </summary>
public class ContainersApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string PostgresImage = "postgres:18.6-alpine";
    public const string RedisImage = "redis:8.10.3-alpine";

    /// <summary>The only host interface the test containers' ports are published on (never all interfaces).</summary>
    public const string LoopbackHostIp = "127.0.0.1";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder(PostgresImage)
        .WithDatabase("learning_platform_tests")
        .WithCreateParameterModifier(PublishOnLoopbackOnly)
        .Build();

    private readonly RedisContainer? _redis;

    public ContainersApiFactory()
    {
        _redis = StartRedis
            ? new RedisBuilder(RedisImage).WithCreateParameterModifier(PublishOnLoopbackOnly).Build()
            : null;
    }

    /// <summary>
    /// Publishes every port of a test container on <see cref="LoopbackHostIp"/> only. Testcontainers' port API has no
    /// host-IP parameter, so the Docker create parameters are adjusted after the builder's own configuration.
    /// </summary>
    internal static void PublishOnLoopbackOnly(Docker.DotNet.Models.CreateContainerParameters parameters)
    {
        foreach (var bindings in parameters.HostConfig?.PortBindings?.Values ?? [])
        {
            foreach (var binding in bindings)
            {
                binding.HostIP = LoopbackHostIp;
            }
        }
    }

    /// <summary>
    /// When false, Redis points at an unreachable port so tests can observe a partially unhealthy API.
    /// </summary>
    protected virtual bool StartRedis => true;

    public async Task InitializeAsync()
    {
        await Task.WhenAll(
            _postgres.StartAsync(),
            _redis?.StartAsync() ?? Task.CompletedTask);

        // Migrate before the host starts (Services starts it): the API never migrates by itself, and its startup
        // check (S2.1b, R5) refuses to start against a database whose permission catalog is missing.
        await MigrateDatabaseAsync();
        await OnMigratedAsync();

        // Seed the default-language setting and load the settings now, instead of waiting for the background refresh.
        await Services.GetRequiredService<LocalizationSettingsStore>().RefreshAsync();
    }

    /// <summary>
    /// M1: the environment variable that runs the WHOLE suite with the API connected as the least-privilege role
    /// <c>lp_api</c> (value <c>lp_api</c>): every <see cref="ContainersApiFactory"/> that keeps the default migration then
    /// provisions the roles, migrates as <c>lp_migrator</c> with <c>SET ROLE lp_schema_owner</c>, installs Hangfire, applies
    /// database/scripts/roles/grant-m1-api.PROPOSED.sql and points the API host at <c>lp_api</c>. Test code that seeds or
    /// inspects the database directly keeps the superuser connection (<see cref="PostgresConnectionString"/>). Off by
    /// default; the <c>ApiGrantsTests</c> fixture always uses this model.
    /// </summary>
    public const string ApiRoleVariable = "LP_TESTS_API_DATABASE_ROLE";

    private string? _apiConnectionString;

    /// <summary>Whether this factory's API host connects as <c>lp_api</c> (see <see cref="ApiRoleVariable"/>).</summary>
    protected virtual bool ApiConnectsAsLpApi =>
        string.Equals(Environment.GetEnvironmentVariable(ApiRoleVariable), "lp_api", StringComparison.Ordinal);

    /// <summary>The connection string of the API host: <c>lp_api</c>'s in the least-privilege model, else the superuser's.</summary>
    public string ApiConnectionString => _apiConnectionString ?? _postgres.GetConnectionString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Postgres", ApiConnectionString);
        builder.UseSetting("ConnectionStrings:Redis", _redis?.GetConnectionString() ?? ApiFactory.UnreachableRedis);
        ApiFactory.UseTestDataProtectionCertificate(builder);
        ApiFactory.UseTestJwtSigningKey(builder);
        ApiFactory.UseTestFrontendOrigin(builder);
    }

    /// <summary>
    /// Runs after the migrations and before the host starts (G1 S4b-1: the Worker tests provision the database roles
    /// and install the Hangfire schema here, through the reviewed scripts).
    /// </summary>
    protected virtual Task OnMigratedAsync() => Task.CompletedTask;

    /// <summary>
    /// Applies the migrations before the host starts: by default as the container's superuser. The G1-6a Worker fixtures
    /// override it to migrate as <c>lp_migrator</c> with <c>SET ROLE lp_schema_owner</c> (the proposed migration model).
    /// </summary>
    protected virtual Task MigrateDatabaseAsync() =>
        ApiConnectsAsLpApi ? MigrateForLpApiAsync() : MigrateAsync(_postgres.GetConnectionString());

    /// <summary>M1: the proposed migration model plus the PROPOSED API grants; the API host then connects as <c>lp_api</c>.</summary>
    private async Task MigrateForLpApiAsync()
    {
        var superuser = _postgres.GetConnectionString();
        var database = new Npgsql.NpgsqlConnectionStringBuilder(superuser).Database!;
        await HangfireScripts.MigrateAsSchemaOwnerAndInstallAsync(_postgres, superuser, database);
        await HangfireScripts.ApplyProposedApiGrantsAsync(_postgres, database, new Npgsql.NpgsqlConnectionStringBuilder(superuser).Username!);
        _apiConnectionString = HangfireScripts.ApiConnectionString(superuser, database);
    }

    /// <summary>The PostgreSQL container, for tests that run the reviewed SQL scripts with its own <c>psql</c>.</summary>
    public PostgreSqlContainer PostgresContainer => _postgres;

    /// <summary>The container's connection string, for tests that open their own connections.</summary>
    public string PostgresConnectionString => _postgres.GetConnectionString();

    /// <summary>The Redis container (<c>null</c> without Redis), for tests that pause it to simulate an outage (C.1b).</summary>
    protected DotNet.Testcontainers.Containers.IContainer? RedisContainer => _redis;

    /// <summary>
    /// Applies every migration to <paramref name="connectionString"/> without starting the API host, with the same
    /// provider settings as Infrastructure (history table <c>public.__ef_migrations_history</c>, snake_case names).
    /// <paramref name="target"/> limits the migrations (for example, to test a database before the permission tables).
    /// </summary>
    public static async Task MigrateAsync(string connectionString, string? target = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "public"))
            .UseSnakeCaseNamingConvention()
            .Options;
        await using var db = new AppDbContext(options);
        await db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().MigrateAsync(target);
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
        if (_redis is not null)
        {
            await _redis.DisposeAsync();
        }
    }
}

/// <summary>
/// Real PostgreSQL container, unreachable Redis.
/// </summary>
public sealed class RedisUnavailableApiFactory : ContainersApiFactory
{
    protected override bool StartRedis => false;
}
