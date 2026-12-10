using LearningPlatform.Application.Content.Assets;
using LearningPlatform.Application.Content.Assets.Objects;
using LearningPlatform.Domain.Content;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LearningPlatform.Infrastructure.Content;

/// <summary>
/// Content assets (OB-61): writes are single SQL statements in the caller's transaction (never change tracking), like
/// the other content writes; a statement that matches no row throws, so the transaction rolls back. Reads are
/// projected, without tracking.
/// </summary>
internal sealed class ContentAssetRepository(AppDbContext db) : IContentAssetRepository
{
    /// <summary>Raised by <c>content.version_assets_attach_object</c> when the key has no live reservation (OB-61).</summary>
    internal const string ReservationExpired = "LPA01";

    public async Task InsertAsync(NewContentAsset asset, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(asset);
        RequireTransaction();
        int inserted;
        try
        {
            inserted = await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO content.version_assets (id, version_id, kind, file_name, size_bytes, sha256, storage_key, created_by, created_at)
                VALUES ({asset.Id}, {asset.VersionId}, {asset.Kind.ToString()}, {asset.FileName}, {asset.SizeBytes}, {asset.Sha256},
                        {asset.StorageKey}, {asset.CreatedBy}, {asset.CreatedAt})
                """, cancellationToken);
        }
        catch (PostgresException exception) when (exception.SqlState == ReservationExpired)
        {
            // OB-61: the trigger refused to attach the object (no live reservation); the transaction rolls back.
            throw new ContentAssetReservationExpiredException();
        }

        Expect(inserted, "insert asset");
    }

    public async Task<ContentAssetRow?> FindAsync(Guid versionId, Guid assetId, CancellationToken cancellationToken = default) =>
        await db.Set<ContentAsset>().AsNoTracking()
            .Where(asset => asset.Id == assetId && asset.VersionId == versionId)
            .Select(asset => new ContentAssetRow(asset.Id, asset.VersionId, asset.Kind, asset.FileName, asset.SizeBytes, asset.Sha256, asset.StorageKey, asset.CreatedBy, asset.CreatedAt))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task DeleteAsync(Guid assetId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        Expect(await db.Database.ExecuteSqlAsync($"DELETE FROM content.version_assets WHERE id = {assetId}", cancellationToken), "delete asset");
    }

    public async Task<ContentAssetAccessRow?> FindForReadAsync(Guid itemId, Guid versionId, Guid? assetId, CancellationToken cancellationToken = default)
    {
        var row = await db.Set<ContentItem>().AsNoTracking()
            .Where(item => item.Id == itemId)
            .Select(item => new
            {
                item.ClassId,
                Version = db.Set<ContentVersion>()
                    .Where(version => version.Id == versionId && version.ItemId == itemId)
                    .Select(version => new ContentAssetVersionRow(version.State, version.AuthorId, version.SubmittedAt != null))
                    .FirstOrDefault(),
                Asset = assetId == null
                    ? null
                    : db.Set<ContentAsset>()
                        .Where(asset => asset.Id == assetId && asset.VersionId == versionId)
                        .Select(asset => new ContentAssetRow(asset.Id, asset.VersionId, asset.Kind, asset.FileName, asset.SizeBytes, asset.Sha256, asset.StorageKey, asset.CreatedBy, asset.CreatedAt))
                        .FirstOrDefault(),
            })
            .SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : new ContentAssetAccessRow(row.ClassId, row.Version, row.Asset);
    }

    public async Task<(IReadOnlyList<ContentAssetRow> Items, int TotalCount)> ListAsync(
        Guid versionId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = db.Set<ContentAsset>().AsNoTracking().Where(asset => asset.VersionId == versionId);
        var total = await query.CountAsync(cancellationToken);
        var items = total == 0
            ? []
            : await query
                .OrderBy(asset => asset.CreatedAt).ThenBy(asset => asset.Id)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(asset => new ContentAssetRow(asset.Id, asset.VersionId, asset.Kind, asset.FileName, asset.SizeBytes, asset.Sha256, asset.StorageKey, asset.CreatedBy, asset.CreatedAt))
                .ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<int> CountAsync(Guid versionId, CancellationToken cancellationToken = default) =>
        db.Set<ContentAsset>().AsNoTracking().CountAsync(asset => asset.VersionId == versionId, cancellationToken);

    public async Task<IReadOnlyList<ContentAssetRow>> ListForVersionsAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(versionIds);
        if (versionIds.Count == 0)
        {
            return [];
        }

        var ids = versionIds.Distinct().ToArray();
        return await db.Set<ContentAsset>().AsNoTracking()
            .Where(asset => ids.Contains(asset.VersionId))
            .OrderBy(asset => asset.VersionId).ThenBy(asset => asset.CreatedAt).ThenBy(asset => asset.Id)
            .Select(asset => new ContentAssetRow(asset.Id, asset.VersionId, asset.Kind, asset.FileName, asset.SizeBytes, asset.Sha256, asset.StorageKey, asset.CreatedBy, asset.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Content writes must run inside ITransactionRunner.");
        }
    }

    private static void Expect(int rows, string statement)
    {
        if (rows != 1)
        {
            throw new InvalidOperationException($"Content: {statement} affected {rows} rows.");
        }
    }
}
