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

    // preserveStaticLogger: the console logger above stays the static Log.Logger, so the final Log.Fatal below is still
    // written after a failed start has disposed the host and its logger (G1 S4b-1; before, that message was lost).
    builder.Services.AddSerilog(
        (services, logger) => logger
            .ReadFrom.Configuration(builder.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext(),
        preserveStaticLogger: true);

    // The Worker's whole composition (G1 S4a): Application and Infrastructure, provider validation in every environment,
    // the 150-second shutdown timeout, Data Protection without key generation, the readiness checks and the per-cycle
    // runner. Shared with the integration tests, so they build exactly this host.
    builder.AddLearningPlatformWorker();

    builder.Services.AddScoped<ICurrentUser, SystemCurrentUser>();
    builder.Services.AddSingleton<IRequestContext, SystemRequestContext>();
    builder.Services.AddSingleton<ICurrentUserProfile, SystemCurrentUserProfile>();

    var host = builder.Build();
    host.Run();
    return 0;
}
catch (WorkerStartupRefusedException ex)
{
    // G1 S4b-1 (D-8): a refused startup (the Hangfire schema missing or mismatched, or PostgreSQL unreachable) exits
    // with code 1. The exception carries a fixed message and no inner exception.
    Log.Fatal("LearningPlatform.Worker refused to start: {Reason}", ex.Message);
    return 1;
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "LearningPlatform.Worker terminated unexpectedly");
    return 1;
}
finally
{
    Log.CloseAndFlush();
}
