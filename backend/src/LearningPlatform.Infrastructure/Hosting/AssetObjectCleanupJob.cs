using Hangfire;
using LearningPlatform.Application.Content.Assets.Objects;
using Microsoft.Extensions.Logging;

namespace LearningPlatform.Infrastructure.Hosting;

/// <summary>
/// The hourly OB-61 object cleanup (<see cref="WorkerHangfire.AssetObjectCleanupJobId"/>): one run of
/// <see cref="CleanUpAssetObjectsHandler"/>, bounded by <see cref="AssetObjectCleanupSettings"/> (at most one batch of
/// at most 10 rows, within 180 seconds). The database claims and leases make overlapping or interrupted runs safe, so
/// Hangfire never retries (<c>Attempts = 0</c>): the next hourly run continues. It never lists the bucket; it touches
/// only keys the database returns.
/// <para>
/// Diagnostics as for the dispatch job (D-6): a failure is logged as its sanitized summary only and replaced by
/// <see cref="WorkerJobFailedException"/>; a cancellation during shutdown becomes a fresh
/// <see cref="OperationCanceledException"/>. The run logs counts only, never a key.
/// </para>
/// </summary>
public sealed class AssetObjectCleanupJob(CleanUpAssetObjectsHandler handler, ILogger<AssetObjectCleanupJob> logger)
{
    [AutomaticRetry(Attempts = 0)]
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            var result = await handler.RunOnceAsync(cancellationToken);
            logger.LogInformation(
                "Asset object cleanup ended: quarantined {Quarantined}, claimed {Claimed}, deleted {Deleted}, purged {Purged}, failed {Failed}, lost claims {LostClaims}.",
                result.Quarantined, result.Claimed, result.Deleted, result.Purged, result.Failed, result.LostClaims);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception exception)
        {
            var summary = WorkerExceptionSummary.Describe(exception);
            logger.LogError("The asset object cleanup failed ({ExceptionType}); its claims recover through their leases.", summary);
            throw new WorkerJobFailedException(summary);
        }
    }
}
