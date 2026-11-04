using Microsoft.Extensions.Hosting;

namespace LearningPlatform.Infrastructure.Platform.Localization;

/// <summary>
/// Loads the localization settings at startup and then every
/// <see cref="LocalizationConfiguration.RefreshInterval"/>. Runs in the background, so a slow or
/// unavailable database never delays startup or requests. It does not apply migrations.
/// </summary>
internal sealed class LocalizationSettingsRefreshService(
    LocalizationSettingsStore store,
    LocalizationConfiguration configuration,
    TimeProvider timeProvider) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await store.RefreshAsync(stoppingToken);

            try
            {
                await Task.Delay(configuration.RefreshInterval, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
