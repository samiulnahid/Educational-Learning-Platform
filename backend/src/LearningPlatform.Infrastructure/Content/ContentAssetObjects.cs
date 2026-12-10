using System.Data.Common;
using LearningPlatform.Application.Content.Assets.Objects;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LearningPlatform.Infrastructure.Content;

/// <summary>
/// The API's side of the OB-61 object tracking: calls of the <c>content</c> SECURITY DEFINER functions only (the API
/// role has no privilege on <c>content.asset_objects</c> itself). Keys are passed as parameters, never composed.
/// </summary>
internal sealed partial class ContentAssetObjects(AppDbContext db, ILogger<ContentAssetObjects> logger) : IContentAssetObjects
{
    /// <summary>The limit of one best-effort statement (quarantine, completed release).</summary>
    internal static readonly TimeSpan BestEffortTimeout = TimeSpan.FromSeconds(5);

    public async Task ReserveAsync(string storageKey, TimeSpan lifetime, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);
        if (db.Database.CurrentTransaction is not null)
        {
            // A reservation must be committed before the object is written, whatever happens to a surrounding transaction.
            throw new InvalidOperationException("A reservation is never made inside a transaction.");
        }

        await db.Database.ExecuteSqlAsync($"SELECT content.reserve_asset_object({storageKey}, {lifetime})", cancellationToken);
    }

    public Task<bool> TryQuarantineAsync(string storageKey) =>
        BestEffortAsync(storageKey, "quarantine", token => db.Database
            .SqlQuery<bool>($"SELECT content.quarantine_asset_object({storageKey}) AS \"Value\"")
            .SingleAsync(token));

    public Task<bool> TryRetireUnwrittenAsync(string storageKey) =>
        BestEffortAsync(storageKey, "retire", token => db.Database
            .SqlQuery<bool>($"SELECT content.retire_unwritten_asset_object({storageKey}) AS \"Value\"")
            .SingleAsync(token));

    public Task<bool> TryCompleteReleaseAsync(string storageKey) =>
        BestEffortAsync(storageKey, "complete release", token => db.Database
            .SqlQuery<bool>($"SELECT content.complete_asset_object_release({storageKey}) AS \"Value\"")
            .SingleAsync(token));

    /// <summary>One statement within <see cref="BestEffortTimeout"/>; a failure is logged (type only) and answers <c>false</c>.</summary>
    private async Task<bool> BestEffortAsync(string storageKey, string action, Func<CancellationToken, Task<bool>> statement)
    {
        using var limit = new CancellationTokenSource(BestEffortTimeout);
        try
        {
            var done = await statement(limit.Token);
            if (!done)
            {
                LogNotApplied(logger, action, storageKey);
            }

            return done;
        }
        catch (Exception exception) when (exception is DbException or OperationCanceledException or InvalidOperationException or TimeoutException)
        {
            LogFailed(logger, action, storageKey, exception.GetType().Name);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Asset object tracking: {Action} of object {Key} did not apply (the row was not in the expected state); the cleanup handles it")]
    private static partial void LogNotApplied(ILogger logger, string action, string key);

    [LoggerMessage(Level = LogLevel.Error, Message = "Asset object tracking: {Action} of object {Key} failed ({ExceptionType}); the cleanup handles it")]
    private static partial void LogFailed(ILogger logger, string action, string key, string exceptionType);
}

/// <summary>
/// The Worker's side of the OB-61 object tracking: calls of the <c>content</c> SECURITY DEFINER functions only (the
/// Worker role has no privilege on <c>content.asset_objects</c> itself). Each call is one autocommitted statement.
/// </summary>
internal sealed class AssetObjectCleanupStore(AppDbContext db) : IAssetObjectCleanupStore
{
    public Task<int> QuarantineInconsistentAsync(CancellationToken cancellationToken = default) =>
        db.Database.SqlQuery<int>($"SELECT content.quarantine_inconsistent_asset_objects() AS \"Value\"").SingleAsync(cancellationToken);

    public async Task<IReadOnlyList<ClaimedAssetObject>> ClaimAsync(int limit, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, AssetObjectCleanupSettings.MaxClaim);
        var rows = await db.Database
            .SqlQuery<ClaimRow>($"SELECT storage_key, claim_id, purge FROM content.claim_asset_objects({limit})")
            .ToListAsync(cancellationToken);
        return rows.Select(row => new ClaimedAssetObject(row.StorageKey, row.ClaimId, row.Purge)).ToArray();
    }

    public Task<bool> CompleteDeleteAsync(ClaimedAssetObject claimed, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(claimed);
        return db.Database
            .SqlQuery<bool>($"SELECT content.complete_asset_object_delete({claimed.StorageKey}, {claimed.ClaimId}) AS \"Value\"")
            .SingleAsync(cancellationToken);
    }

    public Task<bool> CompletePurgeAsync(ClaimedAssetObject claimed, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(claimed);
        return db.Database
            .SqlQuery<bool>($"SELECT content.complete_asset_object_purge({claimed.StorageKey}, {claimed.ClaimId}) AS \"Value\"")
            .SingleAsync(cancellationToken);
    }

    public Task<bool> RecordFailureAsync(ClaimedAssetObject claimed, string errorCode, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(claimed);
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        return db.Database
            .SqlQuery<bool>($"SELECT content.record_asset_object_failure({claimed.StorageKey}, {claimed.ClaimId}, {errorCode}) AS \"Value\"")
            .SingleAsync(cancellationToken);
    }

    /// <summary>The columns use the snake_case naming convention of the model (storage_key, claim_id, purge).</summary>
    private sealed class ClaimRow
    {
        public string StorageKey { get; init; } = "";

        public Guid ClaimId { get; init; }

        public bool Purge { get; init; }
    }
}
