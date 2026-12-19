using LearningPlatform.Application.Content.Videos;
using LearningPlatform.Domain.Content;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Content;

/// <summary>
/// L3.1: <see cref="IContentVideoRepository"/> with explicit SQL (writes) and no-tracking reads. Every write needs the
/// caller's transaction; status changes go through <c>content.record_video_status</c> only (the same function the
/// Worker will call in L3.2). The database triggers enforce the rest (Draft-only links, Video items only, the
/// transitions, a ready video before submit and publish).
/// </summary>
internal sealed class ContentVideoRepository(AppDbContext db) : IContentVideoRepository
{
    public async Task InsertReservationAsync(NewContentVideo video, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(video);
        RequireTransaction();
        var inserted = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO content.videos (id, item_id, version_id, class_id, status, max_bytes, max_duration_seconds, created_by, created_at, status_changed_at)
            VALUES ({video.Id}, {video.ItemId}, {video.VersionId}, {video.ClassId}, {nameof(VideoStatus.Reserved)}, {video.MaxBytes},
                    {video.MaxDurationSeconds}, {video.CreatedBy}, {video.CreatedAt}, {video.CreatedAt})
            """, cancellationToken);
        Expect(inserted, "insert video reservation");
    }

    public async Task<ContentVideoRow?> FindPendingReservationAsync(Guid versionId, CancellationToken cancellationToken = default) =>
        await Rows()
            .Where(video => video.VersionId == versionId && video.Status == VideoStatus.Reserved)
            .Select(Projection)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<ContentVideoRow?> GetAsync(Guid videoId, CancellationToken cancellationToken = default) =>
        await Rows().Where(video => video.Id == videoId).Select(Projection).SingleOrDefaultAsync(cancellationToken);

    public async Task<VideoStatusTransition> RecordStatusAsync(VideoStatusChange change, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);
        RequireTransaction();
        var row = await db.Database.SqlQuery<TransitionRow>(
            $"""
            SELECT previous_status, current_status, failure_code
            FROM content.record_video_status({change.VideoId}::uuid, {change.Status.ToString()}::text, {change.ProviderVideoId}::text,
                                             {change.UploadExpiresAt}::timestamptz, {change.SizeBytes}::bigint, {change.DurationSeconds}::integer,
                                             {change.Failure?.ToString()}::text, {at}::timestamptz)
            """).SingleAsync(cancellationToken);
        return new VideoStatusTransition(
            Enum.Parse<VideoStatus>(row.PreviousStatus),
            Enum.Parse<VideoStatus>(row.CurrentStatus),
            row.FailureCode is null ? null : Enum.Parse<VideoFailure>(row.FailureCode));
    }

    public async Task LinkAsync(Guid versionId, Guid videoId, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        // Delete and insert (no upsert): the API has no UPDATE privilege on the table.
        await db.Database.ExecuteSqlAsync($"DELETE FROM content.version_videos WHERE version_id = {versionId}", cancellationToken);
        Expect(
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO content.version_videos (version_id, video_id, linked_at) VALUES ({versionId}, {videoId}, {at})", cancellationToken),
            "link video");
        await TouchDraftAsync(versionId, cancellationToken);
    }

    public async Task<bool> UnlinkAsync(Guid versionId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var deleted = await db.Database.ExecuteSqlAsync($"DELETE FROM content.version_videos WHERE version_id = {versionId}", cancellationToken);
        if (deleted == 0)
        {
            return false;
        }

        await TouchDraftAsync(versionId, cancellationToken);
        return true;
    }

    public async Task<IReadOnlyDictionary<Guid, ContentVideoRow>> ForVersionsAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(versionIds);
        if (versionIds.Count == 0)
        {
            return new Dictionary<Guid, ContentVideoRow>();
        }

        var ids = versionIds.Distinct().ToArray();
        // Projected in SQL: only the columns the API may read (never the class or the creator; column-level grants).
        var rows = await (
                from link in db.Set<ContentVersionVideo>().AsNoTracking()
                join video in Rows() on link.VideoId equals video.Id
                where ids.Contains(link.VersionId)
                select new
                {
                    link.VersionId,
                    Row = new ContentVideoRow(
                        video.Id,
                        video.ItemId,
                        video.VersionId,
                        video.ProviderVideoId,
                        video.Status,
                        video.FailureCode,
                        video.MaxBytes,
                        video.MaxDurationSeconds,
                        video.SizeBytes,
                        video.DurationSeconds,
                        video.UploadExpiresAt,
                        video.CreatedAt,
                        video.StatusChangedAt,
                        video.ReadyAt),
                })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(row => row.VersionId, row => row.Row);
    }

    /// <summary>The Draft's row is rewritten (no value changes) so its xmin token moves, as for a translation change.</summary>
    private async Task TouchDraftAsync(Guid versionId, CancellationToken cancellationToken) =>
        Expect(
            await db.Database.ExecuteSqlAsync($"UPDATE content.versions SET state = state WHERE id = {versionId} AND state = 'Draft'", cancellationToken),
            "touch draft");

    private IQueryable<ContentVideo> Rows() => db.Set<ContentVideo>().AsNoTracking();

    private static readonly System.Linq.Expressions.Expression<Func<ContentVideo, ContentVideoRow>> Projection = video => new ContentVideoRow(
        video.Id,
        video.ItemId,
        video.VersionId,
        video.ProviderVideoId,
        video.Status,
        video.FailureCode,
        video.MaxBytes,
        video.MaxDurationSeconds,
        video.SizeBytes,
        video.DurationSeconds,
        video.UploadExpiresAt,
        video.CreatedAt,
        video.StatusChangedAt,
        video.ReadyAt);

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Content video writes run inside the caller's transaction.");
        }
    }

    private static void Expect(int rows, string what)
    {
        if (rows != 1)
        {
            throw new InvalidOperationException($"Content write '{what}' changed {rows} rows instead of one; the lock protocol was not followed.");
        }
    }

    /// <summary>The columns use the snake_case naming convention of the model.</summary>
    private sealed class TransitionRow
    {
        public string PreviousStatus { get; init; } = string.Empty;

        public string CurrentStatus { get; init; } = string.Empty;

        public string? FailureCode { get; init; }
    }
}
