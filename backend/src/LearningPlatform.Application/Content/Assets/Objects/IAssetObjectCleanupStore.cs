namespace LearningPlatform.Application.Content.Assets.Objects;

/// <summary>
/// The Worker's side of the OB-61 object tracking (Decision I3: purpose-built, implemented with database functions
/// only). Which rows are due, the lease and the retention are fixed in the database; only the batch size is passed.
/// </summary>
public interface IAssetObjectCleanupStore
{
    /// <summary>Quarantines Pending or Released rows whose key has an asset row (an inconsistency); returns how many.</summary>
    Task<int> QuarantineInconsistentAsync(CancellationToken cancellationToken = default);

    /// <summary>Claims at most <paramref name="limit"/> (1 to 10) due rows, skipping rows another run holds.</summary>
    Task<IReadOnlyList<ClaimedAssetObject>> ClaimAsync(int limit, CancellationToken cancellationToken = default);

    /// <summary>The claimed object is deleted (or was gone): a tombstone is kept. <c>false</c> when the claim was lost.</summary>
    Task<bool> CompleteDeleteAsync(ClaimedAssetObject claimed, CancellationToken cancellationToken = default);

    /// <summary>The object was deleted a second time after the retention: the row is removed. <c>false</c> when the claim was lost.</summary>
    Task<bool> CompletePurgeAsync(ClaimedAssetObject claimed, CancellationToken cancellationToken = default);

    /// <summary>A delete failed (<paramref name="errorCode"/>: a fixed code, never a message); the row stays claimed until its lease ends.</summary>
    Task<bool> RecordFailureAsync(ClaimedAssetObject claimed, string errorCode, CancellationToken cancellationToken = default);
}

/// <summary>A claimed row: delete its object (then keep a tombstone), or, when <see cref="Purge"/>, delete it a second time and remove the row.</summary>
public sealed record ClaimedAssetObject(string StorageKey, Guid ClaimId, bool Purge);
