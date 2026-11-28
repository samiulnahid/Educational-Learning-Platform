using LearningPlatform.Application.Platform.CacheGenerations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LearningPlatform.Infrastructure.Platform.CacheGenerations;

/// <summary>
/// C.1b: replaces the Student academic cache generation when the API starts, so data changed outside the API (a
/// migration or a deployment) is never answered from entries written before. Several instances starting together each
/// write a new random token in one atomic statement; the last one wins and every instance reads it from the database
/// on each request, so they always agree. A database that is unreachable at startup is logged and does not stop the
/// API (as for the localization settings); the writes still rotate the token, and manual SQL changes need a rotation
/// (backend README). Runs as a hosted service, so the bootstrap command mode and the EF tools never run it.
/// </summary>
internal sealed partial class CacheGenerationStartupRotation(
    IServiceScopeFactory scopes,
    ILogger<CacheGenerationStartupRotation> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ICacheGenerationStore>()
                .RotateAsync(CacheGeneration.StudentAcademic, cancellationToken);
            LogRotated(logger);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogRotationFailed(logger, ex);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Student academic cache generation rotated at startup.")]
    private static partial void LogRotated(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Student academic cache generation could not be rotated at startup; it is rotated by the next academic write.")]
    private static partial void LogRotationFailed(ILogger logger, Exception exception);
}
