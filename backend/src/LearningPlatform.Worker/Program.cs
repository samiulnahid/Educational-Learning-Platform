using LearningPlatform.Application;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Infrastructure;
using LearningPlatform.Worker.Common;
using Serilog;

// Minimal console logger for failures that happen before the host's logging is configured.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateLogger();

try
{
    var builder = Host.CreateApplicationBuilder(args);

    builder.Services.AddSerilog((services, logger) => logger
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext());

    builder.Services
        .AddApplication()
        .AddInfrastructure(builder.Configuration);

    builder.Services.AddScoped<ICurrentUser, SystemCurrentUser>();

    // Background jobs (Hangfire server and recurring jobs) are registered here from step F3 onward.

    var host = builder.Build();
    host.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "LearningPlatform.Worker terminated unexpectedly");
    throw;
}
finally
{
    Log.CloseAndFlush();
}
