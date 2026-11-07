using LearningPlatform.API.Common.Commands;
using LearningPlatform.API.Common.Extensions;
using LearningPlatform.Application;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Infrastructure;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Serilog;

// Minimal console logger for failures that happen before the host's logging is configured.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateLogger();

try
{
    // One-shot command mode (S1-D): only when the first argument is exactly "bootstrap-superadmin".
    var bootstrapSuperAdmin = BootstrapSuperAdminCli.IsRequested(args);
    var builder = WebApplication.CreateBuilder(bootstrapSuperAdmin ? args[1..] : args);

    builder.Services.AddSerilog((services, logger) => logger
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext());

    builder.Services
        .AddApplication()
        .AddInfrastructure(builder.Configuration)
        .AddApiServices(builder.Configuration);

    if (bootstrapSuperAdmin)
    {
        builder.Services.Replace(ServiceDescriptor.Singleton(BootstrapSuperAdminCli.CreateRequestContext()));
    }

    var app = builder.Build();

    if (bootstrapSuperAdmin)
    {
        // The web server and the hosted services are never started in command mode.
        await using (app)
        {
            var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("LearningPlatform.API.Bootstrap");
            return await BootstrapSuperAdminCli.RunAsync(app.Services, app.Configuration, logger);
        }
    }

    app.UseApiPipeline();

    app.Run();
    return 0;
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "LearningPlatform.API terminated unexpectedly");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

/// <summary>
/// Exposed for <c>WebApplicationFactory&lt;Program&gt;</c> in integration tests.
/// </summary>
public partial class Program;
