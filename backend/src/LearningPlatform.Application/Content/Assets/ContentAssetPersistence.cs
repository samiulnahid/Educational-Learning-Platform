using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content.Assets;

/// <summary>
/// Persistence of content assets (OB-61; Decision I3). Writes run inside the content write path
/// (<see cref="ContentCommands"/>: class lock, then item lock); the database allows inserts and deletes only while the
/// version is a Draft and never an update. Reads are projected, without tracking, one statement each.
/// </summary>
public interface IContentAssetRepository
{
    Task InsertAsync(NewContentAsset asset, CancellationToken cancellationToken = default);

    /// <summary>One asset of one version (inside the write transaction); <c>null</c> when it is not that version's.</summary>
    Task<ContentAssetRow?> FindAsync(Guid versionId, Guid assetId, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid assetId, CancellationToken cancellationToken = default);

    /// <summary>
    /// One statement: the class of the item; the read-rule fields of the version when it belongs to the item
    /// (<c>Version</c> null otherwise); and, when <paramref name="assetId"/> is given, that asset when it belongs to the
    /// version (<c>Asset</c> null otherwise). <c>null</c> when the item does not exist.
    /// </summary>
    Task<ContentAssetAccessRow?> FindForReadAsync(Guid itemId, Guid versionId, Guid? assetId, CancellationToken cancellationToken = default);

    /// <summary>The assets of one version, oldest first, paged in SQL, with the exact count.</summary>
    Task<(IReadOnlyList<ContentAssetRow> Items, int TotalCount)> ListAsync(Guid versionId, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>The number of assets of a version (called under the item lock to enforce the per-version limit).</summary>
    Task<int> CountAsync(Guid versionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The assets of the given versions (one query), ordered by version, then oldest first. Used for the item detail
    /// (the caller passes only the versions the viewer may see) and to copy a source version's files.
    /// </summary>
    Task<IReadOnlyList<ContentAssetRow>> ListForVersionsAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken = default);
}

public sealed record NewContentAsset(
    Guid Id, Guid VersionId, ContentAssetKind Kind, string FileName, long SizeBytes, byte[] Sha256, string StorageKey, Guid CreatedBy, DateTimeOffset CreatedAt);

public sealed record ContentAssetRow(
    Guid Id, Guid VersionId, ContentAssetKind Kind, string FileName, long SizeBytes, byte[] Sha256, string StorageKey, Guid CreatedBy, DateTimeOffset CreatedAt);

/// <summary>What a read of a version's assets needs: scope (the item's class), the version's read rule and the asset.</summary>
public sealed record ContentAssetAccessRow(Guid ClassId, ContentAssetVersionRow? Version, ContentAssetRow? Asset);

/// <summary>The fields of the C0 read rule of one version.</summary>
public sealed record ContentAssetVersionRow(ContentVersionState State, Guid AuthorId, bool WasSubmitted);
