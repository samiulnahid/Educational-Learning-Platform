using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>
/// Hosts the real API in memory without Docker. PostgreSQL and Redis point at an unreachable port,
/// so readiness reports Unhealthy deterministically. Tests that need real dependencies use
/// <see cref="ContainersApiFactory"/> instead. Subclasses add settings or services on top
/// (call <c>base.ConfigureWebHost</c> first).
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public const string UnreachablePostgres =
        "Host=127.0.0.1;Port=1;Database=learning_platform_tests;Username=test;Password=test;Timeout=2";

    public const string UnreachableRedis = "127.0.0.1:1,connectTimeout=2000,connectRetry=1,asyncTimeout=2000";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Postgres", UnreachablePostgres);
        builder.UseSetting("ConnectionStrings:Redis", UnreachableRedis);
        builder.UseSetting("Swagger:Enabled", "true");
    }
}
