using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>
/// Hosts the real API in memory. Until the database container is introduced (step F3), the
/// connection string points at an unreachable port so readiness reports Unhealthy deterministically.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string UnreachablePostgres =
        "Host=127.0.0.1;Port=1;Database=learning_platform_tests;Username=test;Password=test;Timeout=2";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Postgres", UnreachablePostgres);
        builder.UseSetting("Swagger:Enabled", "true");
    }
}
