using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content.Videos.StatusSync;

/// <summary>
/// The Worker's side of the L3.2a B2 video status synchronization (Decision I3: purpose-built, implemented with two
/// database functions only). Which videos are due, the claim lease and the re-check interval are fixed in the database;
/// only the batch size is passed. The Worker has no privilege on any video or audit table.
/// </summary>
public interface IVideoStatusSyncStore
{
    /// <summary>
    /// Claims at most <paramref name="limit"/> (1 to <see cref="VideoStatusSyncSettings.MaxClaim"/>) due videos (pending,
    /// with a provider id; never checked first, then the oldest check), skipping videos another run holds.
    /// </summary>
    Task<IReadOnlyList<ClaimedVideoCheck>> ClaimAsync(int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records one check of a claimed video, fenced by its claim: applies <see cref="VideoCheckResult.Change"/> (when not
    /// <c>null</c>) and, when the status changed, writes its audit row in the same transaction; then releases the claim.
    /// </summary>
    Task<VideoCheckOutcome> RecordAsync(VideoCheckResult result, CancellationToken cancellationToken = default);
}

/// <summary>A claimed video: what the shared status mapping needs, and the claim that fences its record.</summary>
public sealed record ClaimedVideoCheck(Guid VideoId, Guid ClaimId, string ProviderVideoId, VideoStatus Status, DateTimeOffset? UploadExpiresAt);

/// <summary>
/// The result of one check: the change to apply (<c>null</c>: checked, nothing changes), the time it was observed, and
/// the run's correlation id and trace id for the audit row (D4).
/// </summary>
public sealed record VideoCheckResult(ClaimedVideoCheck Claim, VideoStatusChange? Change, DateTimeOffset At, string CorrelationId, string? TraceId);

/// <summary>What recording a check did.</summary>
public enum VideoCheckOutcome
{
    /// <summary>The status changed (and its audit row was written).</summary>
    Changed,

    /// <summary>Nothing changed (no change requested, a repeated report, or a final video).</summary>
    Unchanged,

    /// <summary>The claim was no longer this run's (its lease ended and another run took it): nothing was written.</summary>
    LostClaim,
}
