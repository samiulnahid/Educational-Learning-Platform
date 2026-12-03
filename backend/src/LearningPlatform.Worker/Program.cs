using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Infrastructure.Hosting;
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

    // The Worker's whole composition (G1 S4a): Application and Infrastructure, provider validation in every environment,
    // the 150-second shutdown timeout, Data Protection without key generation, the readiness checks and the per-cycle
    // runner. Shared with the integration tests, so they build exactly this host.
    builder.AddLearningPlatformWorker();

    builder.Services.AddScoped<ICurrentUser, SystemCurrentUser>();
    builder.Services.AddSingleton<IRequestContext, SystemRequestContext>();
    builder.Services.AddSingleton<ICurrentUserProfile, SystemCurrentUserProfile>();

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
