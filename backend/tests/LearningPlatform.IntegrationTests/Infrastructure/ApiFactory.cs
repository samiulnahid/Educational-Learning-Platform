using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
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
        UseTestDataProtectionCertificate(builder);
        UseTestJwtSigningKey(builder);
        UseTestFrontendOrigin(builder);

        // The database is unreachable here, so the Data Protection key ring (stored in PostgreSQL) cannot
        // load. Anti-forgery tokens therefore use in-memory keys in this host only; the real encrypted,
        // database-stored key ring is covered by the container tests (CsrfWithDatabaseTests, DataProtectionTests).
        builder.ConfigureTestServices(services =>
            services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider()));
    }

    /// <summary>
    /// The frontend origin allowed for CORS and for state-changing requests (S1.3b), and the frontend
    /// base URL that account-email links point to (S1.4c).
    /// </summary>
    public static void UseTestFrontendOrigin(IWebHostBuilder builder)
    {
        builder.UseSetting("Cors:AllowedOrigins:0", TestFrontend.Origin);
        builder.UseSetting("Frontend:BaseUrl", TestFrontend.Origin);

        // Every test request comes from the same (unknown) client IP, so the approved per-IP limits
        // would throttle unrelated tests. The rate-limit tests restore the real limits (UseRealRateLimits).
        builder.UseSetting("RateLimiting:Login:PermitLimit", "100000");
        builder.UseSetting("RateLimiting:LoginEmail:PermitLimit", "100000");
        builder.UseSetting("RateLimiting:Csrf:PermitLimit", "100000");
        builder.UseSetting("RateLimiting:Refresh:PermitLimit", "100000");
        builder.UseSetting("RateLimiting:Logout:PermitLimit", "100000");
        builder.UseSetting("RateLimiting:Language:PermitLimit", "100000");
        builder.UseSetting("RateLimiting:ForgotPassword:PermitLimit", "100000");
        builder.UseSetting("RateLimiting:ForgotPasswordEmail:PermitLimit", "100000");
        builder.UseSetting("RateLimiting:ResetPassword:PermitLimit", "100000");
        builder.UseSetting("RateLimiting:AcceptInvitation:PermitLimit", "100000");
        builder.UseSetting("RateLimiting:InvitationCreate:PermitLimit", "100000");
        builder.UseSetting("RateLimiting:InvitationResend:PermitLimit", "100000");
        builder.UseSetting("RateLimiting:PasswordChange:PermitLimit", "100000");
        builder.UseSetting("RateLimiting:TwoFactor:PermitLimit", "100000");
        builder.UseSetting("RateLimiting:TestAnswerSave:PermitLimit", "100000");
        builder.UseSetting("RateLimiting:VideoPlaybackPerVideo:PermitLimit", "100000");
        builder.UseSetting("RateLimiting:VideoPlaybackPerStudent:PermitLimit", "100000");
    }

    /// <summary>The approved production limits (appsettings.json), for the rate-limit tests.</summary>
    public static void UseRealRateLimits(IWebHostBuilder builder)
    {
        builder.UseSetting("RateLimiting:Login:PermitLimit", "10");
        builder.UseSetting("RateLimiting:LoginEmail:PermitLimit", "5");
        builder.UseSetting("RateLimiting:Csrf:PermitLimit", "60");
        builder.UseSetting("RateLimiting:Refresh:PermitLimit", "30");
        builder.UseSetting("RateLimiting:Logout:PermitLimit", "20");
        builder.UseSetting("RateLimiting:Language:PermitLimit", "20");
        builder.UseSetting("RateLimiting:ForgotPassword:PermitLimit", "5");
        builder.UseSetting("RateLimiting:ForgotPasswordEmail:PermitLimit", "3");
        builder.UseSetting("RateLimiting:ResetPassword:PermitLimit", "5");
        builder.UseSetting("RateLimiting:AcceptInvitation:PermitLimit", "10");
        builder.UseSetting("RateLimiting:InvitationCreate:PermitLimit", "10");
        builder.UseSetting("RateLimiting:InvitationResend:PermitLimit", "3");
        builder.UseSetting("RateLimiting:PasswordChange:PermitLimit", "5");
        builder.UseSetting("RateLimiting:TwoFactor:PermitLimit", "10");
        builder.UseSetting("RateLimiting:TestAnswerSave:PermitLimit", "120");
        builder.UseSetting("RateLimiting:VideoPlaybackPerVideo:PermitLimit", "5");
        builder.UseSetting("RateLimiting:VideoPlaybackPerStudent:PermitLimit", "20");
    }

    /// <summary>Every API host needs a valid JWT signing key to start (S1.3); tests use a random one.</summary>
    public static void UseTestJwtSigningKey(IWebHostBuilder builder) =>
        builder.UseSetting("Jwt:SigningKey", TestJwt.SigningKey);

    /// <summary>Every API host needs a valid Data Protection certificate to start (decision D7).</summary>
    public static void UseTestDataProtectionCertificate(IWebHostBuilder builder)
    {
        builder.UseSetting("DataProtection:Certificate:Path", TestCertificates.Shared.Path);
        builder.UseSetting("DataProtection:Certificate:Password", TestCertificates.Shared.Password);
    }
}
