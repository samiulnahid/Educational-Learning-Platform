using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Test-only endpoints protected by the fallback policy and by each role policy.</summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/test-auth")]
public sealed class AuthProbeController(ICurrentUser currentUser) : ApiControllerBase
{
    [HttpGet("me")]
    public ActionResult<AuthProbeResponse> Me() => Ok(Describe());

    [HttpGet("anonymous")]
    [AllowAnonymous]
    public ActionResult<AuthProbeResponse> Anonymous() => Ok(Describe());

    [HttpGet("super-admin")]
    [Authorize(Policy = AuthorizationPolicies.SuperAdminOnly)]
    public IActionResult SuperAdmin() => NoContent();

    [HttpGet("staff")]
    [Authorize(Policy = AuthorizationPolicies.Staff)]
    public IActionResult Staff() => NoContent();

    [HttpGet("marketing")]
    [Authorize(Policy = AuthorizationPolicies.MarketingOnly)]
    public IActionResult Marketing() => NoContent();

    [HttpGet("student")]
    [Authorize(Policy = AuthorizationPolicies.StudentOnly)]
    public IActionResult Student() => NoContent();

    [HttpGet("permission/users-read")]
    [RequirePermission(Permissions.UsersRead)]
    public IActionResult UsersRead() => NoContent();

    [HttpGet("permission/audit-and-settings")]
    [RequirePermission(Permissions.AuditRead)]
    [RequirePermission(Permissions.SettingsManage)]
    public IActionResult AuditAndSettings() => NoContent();

    private AuthProbeResponse Describe() =>
        new(currentUser.IsAuthenticated, currentUser.UserId, currentUser.SessionId, currentUser.Role);
}

public sealed record AuthProbeResponse(bool IsAuthenticated, Guid? UserId, Guid? SessionId, string? Role);

/// <summary>
/// API host on a disposable PostgreSQL database (sessions are checked there on every request), with
/// the probe controllers, an adjustable clock, a previous signing key (rotation) and a counter of the
/// database commands each request sends.
/// </summary>
public class AuthApiFactory : ContainersApiFactory
{
    public TestTimeProvider Clock { get; } = new();

    public DbCommandCounter Commands { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Jwt:PreviousSigningKeys:0", TestJwt.PreviousKey);
        builder.ConfigureTestServices(services =>
        {
            services.AddControllers().AddApplicationPart(typeof(AuthProbeController).Assembly);
            services.AddSingleton<TimeProvider>(Clock);
            services.ConfigureDbContext<LearningPlatform.Infrastructure.Persistence.AppDbContext>(options => options.AddInterceptors(Commands));
        });
    }
}

/// <summary>The same host without a reachable database (Redis too), for outage behavior.</summary>
public sealed class UnreachableDatabaseAuthFactory : ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
            services.AddControllers().AddApplicationPart(typeof(AuthProbeController).Assembly));
    }
}

/// <summary>Counts the SQL commands EF sends, so tests can assert the per-request query budget.</summary>
public sealed class DbCommandCounter : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _commands = new();

    public IReadOnlyCollection<string> Commands => _commands.ToArray();

    public void Reset() => _commands.Clear();

    public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
        System.Data.Common.DbCommand command,
        Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        _commands.Enqueue(command.CommandText);
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }
}
