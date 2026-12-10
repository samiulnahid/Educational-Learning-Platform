using LearningPlatform.Application.Common.Storage;

namespace LearningPlatform.Application.Content.Assets.Objects;

/// <summary>
/// The limits of one cleanup run (OB-61, owner decision 2026-12-10). Each step has its own timeout, so a run's length is
/// bounded by construction: the consistency check, then at most <see cref="MaxBatchesPerRun"/> batches, each started only
/// while the time left covers a complete worst-case batch (<see cref="WorstCaseBatch"/>: the claim plus, per row, one
/// delete and one completion). Defaults: 10 + 1 × (10 + 10 × (10 + 5)) = 170 s within the 180-second run deadline, well
/// inside the 15-minute claim lease and Hangfire's 30-minute invisibility timeout, so a healthy run never outlives its
/// claims and is never dispatched twice. Throughput: at most 10 rows per hourly run (240 a day); every orphan takes two
/// passes (the delete, then the purge after the 24-hour retention).
/// </summary>
public sealed class AssetObjectCleanupSettings
{
    /// <summary>The claim lease fixed in <c>content.claim_asset_objects</c>.</summary>
    public static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(15);

    /// <summary>Hangfire's invisibility timeout (the package default the Worker keeps, D-9).</summary>
    public static readonly TimeSpan InvisibilityTimeout = TimeSpan.FromMinutes(30);

    /// <summary>The most rows one claim may take (fixed in <c>content.claim_asset_objects</c>).</summary>
    public const int MaxClaim = 10;

    public int BatchSize { get; init; } = 10;

    public int MaxBatchesPerRun { get; init; } = 1;

    public TimeSpan CheckTimeout { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan ClaimTimeout { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan DeleteTimeout { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan CompletionTimeout { get; init; } = TimeSpan.FromSeconds(5);

    public TimeSpan RunDeadline { get; init; } = TimeSpan.FromSeconds(180);

    /// <summary>The longest a batch can take: the claim, then one delete and one completion (or failure record) per row.</summary>
    public TimeSpan WorstCaseBatch => ClaimTimeout + (BatchSize * (DeleteTimeout + CompletionTimeout));

    /// <summary>Throws when the limits cannot guarantee a run within its deadline, its claims and Hangfire's timeout.</summary>
    public void Validate()
    {
        var positive = CheckTimeout > TimeSpan.Zero && ClaimTimeout > TimeSpan.Zero && DeleteTimeout > TimeSpan.Zero
            && CompletionTimeout > TimeSpan.Zero && RunDeadline > TimeSpan.Zero;
        if (!positive || BatchSize is < 1 or > MaxClaim || MaxBatchesPerRun < 1
            || CheckTimeout + (MaxBatchesPerRun * WorstCaseBatch) > RunDeadline
            || ClaimLease < 5 * RunDeadline
            || 5 * RunDeadline > InvisibilityTimeout)
        {
            throw new InvalidOperationException("The asset object cleanup limits are inconsistent.");
        }
    }
}

/// <summary>What one cleanup run did (counts only; never a key).</summary>
public sealed record AssetObjectCleanupResult(int Quarantined, int Claimed, int Deleted, int Purged, int Failed, int LostClaims);

/// <summary>
/// One run of the OB-61 object cleanup (the Worker's hourly job). In order:
/// <list type="number">
/// <item>Quarantines inconsistent rows (a Pending or Released key that has an asset row): never deleted.</item>
/// <item>Claims at most <see cref="AssetObjectCleanupSettings.BatchSize"/> due rows (the database decides which are due:
/// expired reservations, released objects, ended leases, tombstones past their retention) — only while the time left
/// covers a complete worst-case batch.</item>
/// <item>Deletes each claimed object (a missing one is fine), then records it: a tombstone after the first delete, the
/// row removed after the second. A failed or timed-out delete is recorded with a fixed code and the row stays claimed;
/// its lease ends and a later run tries again.</item>
/// </list>
/// Fails closed: any database error ends the run (its claims recover through the lease); nothing is ever deleted
/// because a query failed, since only rows the database positively returns are touched. Logs nothing (the job logs the
/// counts).
/// </summary>
public sealed class CleanUpAssetObjectsHandler(
    IAssetObjectCleanupStore objects,
    IFileStore files,
    AssetObjectCleanupSettings settings,
    TimeProvider timeProvider)
{
    public async Task<AssetObjectCleanupResult> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        settings.Validate();
        var started = timeProvider.GetTimestamp();
        var quarantined = await BoundedAsync(settings.CheckTimeout, token => objects.QuarantineInconsistentAsync(token), cancellationToken);
        int claimed = 0, deleted = 0, purged = 0, failed = 0, lost = 0;
        for (var batch = 0; batch < settings.MaxBatchesPerRun; batch++)
        {
            // Never start a batch that might not finish before the deadline (and so within its claims' lease).
            if (settings.RunDeadline - timeProvider.GetElapsedTime(started) < settings.WorstCaseBatch)
            {
                break;
            }

            var rows = await BoundedAsync(settings.ClaimTimeout, token => objects.ClaimAsync(settings.BatchSize, token), cancellationToken);
            claimed += rows.Count;
            foreach (var row in rows)
            {
                var failure = await DeleteAsync(row.StorageKey, cancellationToken);
                if (failure is not null)
                {
                    failed++;
                    await BoundedAsync(settings.CompletionTimeout, token => objects.RecordFailureAsync(row, failure, token), cancellationToken);
                    continue;
                }

                var completed = await BoundedAsync(
                    settings.CompletionTimeout,
                    token => row.Purge ? objects.CompletePurgeAsync(row, token) : objects.CompleteDeleteAsync(row, token),
                    cancellationToken);
                if (!completed)
                {
                    lost++;
                }
                else if (row.Purge)
                {
                    purged++;
                }
                else
                {
                    deleted++;
                }
            }

            if (rows.Count < settings.BatchSize)
            {
                break;
            }
        }

        return new AssetObjectCleanupResult(quarantined, claimed, deleted, purged, failed, lost);
    }

    /// <summary>Deletes one object within the delete timeout; a fixed failure code, or <c>null</c> on success.</summary>
    private async Task<string?> DeleteAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            await BoundedAsync(settings.DeleteTimeout, async token =>
            {
                await files.DeleteAsync(key, token);
                return true;
            }, cancellationToken);
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return "timeout";
        }
        catch (FileStoreUnavailableException)
        {
            return "storage_unavailable";
        }
        catch (IOException)
        {
            return "io";
        }
        catch (UnauthorizedAccessException)
        {
            return "access_denied";
        }
    }

    private async Task<T> BoundedAsync<T>(TimeSpan limit, Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(limit, timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        return await operation(linked.Token);
    }
}
