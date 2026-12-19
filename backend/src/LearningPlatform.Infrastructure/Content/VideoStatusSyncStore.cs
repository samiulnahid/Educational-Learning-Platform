using LearningPlatform.Application.Content.Videos.StatusSync;
using LearningPlatform.Domain.Content;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Content;

/// <summary>
/// The Worker's side of the L3.2a B2 video status synchronization: calls of two <c>content</c> SECURITY DEFINER
/// functions only (lp_worker has no privilege on <c>content.videos</c>, <c>content.video_status_checks</c> or
/// <c>audit.audit_logs</c>, and no EXECUTE on <c>content.record_video_status</c>). Each call is one statement in its own
/// transaction, so a status and its audit row commit together. Values are passed as parameters, never composed.
/// </summary>
internal sealed class VideoStatusSyncStore(AppDbContext db) : IVideoStatusSyncStore
{
    public async Task<IReadOnlyList<ClaimedVideoCheck>> ClaimAsync(int limit, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, VideoStatusSyncSettings.MaxClaim);
        var rows = await db.Database
            .SqlQuery<ClaimRow>($"SELECT video_id, claim_id, provider_video_id, status, upload_expires_at FROM content.claim_video_status_checks({limit})")
            .ToListAsync(cancellationToken);
        return rows
            .Select(row => new ClaimedVideoCheck(row.VideoId, row.ClaimId, row.ProviderVideoId, Enum.Parse<VideoStatus>(row.Status), row.UploadExpiresAt))
            .ToArray();
    }

    public async Task<VideoCheckOutcome> RecordAsync(VideoCheckResult result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);
        var change = result.Change;
        if (change is not null && change.VideoId != result.Claim.VideoId)
        {
            throw new ArgumentException("The change is not for the claimed video.", nameof(result));
        }

        var row = await db.Database.SqlQuery<RecordRow>(
            $"""
            SELECT outcome
            FROM content.record_video_status_check({result.Claim.VideoId}::uuid, {result.Claim.ClaimId}::uuid,
                                                   {change?.Status.ToString()}::text, {change?.SizeBytes}::bigint,
                                                   {change?.DurationSeconds}::integer, {change?.Failure?.ToString()}::text,
                                                   {result.At}::timestamptz, {result.CorrelationId}::text, {result.TraceId}::text)
            """).SingleAsync(cancellationToken);
        return Enum.Parse<VideoCheckOutcome>(row.Outcome);
    }

    private sealed class ClaimRow
    {
        public Guid VideoId { get; init; }

        public Guid ClaimId { get; init; }

        public string ProviderVideoId { get; init; } = "";

        public string Status { get; init; } = "";

        public DateTimeOffset? UploadExpiresAt { get; init; }
    }

    private sealed class RecordRow
    {
        public string Outcome { get; init; } = "";
    }
}
