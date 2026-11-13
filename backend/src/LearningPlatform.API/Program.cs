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
    // One-shot command modes (S1-D): only when the first argument is exactly "bootstrap-superadmin", or
    // "reset-superadmin-2fa" (the local break-glass of S2.5-11). The web server never starts in either.
    var bootstrapSuperAdmin = BootstrapSuperAdminCli.IsRequested(args);
    var resetTwoFactor = ResetSuperAdminTwoFactorCli.IsRequested(args);
    var commandMode = bootstrapSuperAdmin || resetTwoFactor;

    // The break-glass arguments are read from the command line by the command itself, never as configuration.
    var builder = WebApplication.CreateBuilder(bootstrapSuperAdmin ? args[1..] : resetTwoFactor ? [] : args);

    builder.Services.AddSerilog((services, logger) => logger
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext());

    builder.Services
        .AddApplication()
        .AddInfrastructure(builder.Configuration)
        .AddApiServices(builder.Configuration);

    if (commandMode)
    {
        builder.Services.Replace(ServiceDescriptor.Singleton(BootstrapSuperAdminCli.CreateRequestContext(
            resetTwoFactor ? ResetSuperAdminTwoFactorCli.CommandName : BootstrapSuperAdminCli.CommandName)));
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

    if (resetTwoFactor)
    {
        // The web server and the hosted services are never started in command mode.
        await using (app)
        {
            var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("LearningPlatform.API.BreakGlass");
            return await ResetSuperAdminTwoFactorCli.RunAsync(app.Services, args, logger);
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
