using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content.Videos;

/// <summary>
/// L3.1: the videos of content versions (Decision I3: purpose-built; explicit SQL in Infrastructure). Writes need the
/// caller's transaction; every status change goes through the database function <c>content.record_video_status</c>,
/// which the Worker (L3.2) will call too, so the state machine and the limits are enforced in one place.
/// </summary>
public interface IContentVideoRepository
{
    /// <summary>Inserts a <see cref="VideoStatus.Reserved"/> row for a Draft (the database checks the Draft and the item type).</summary>
    Task InsertReservationAsync(NewContentVideo video, CancellationToken cancellationToken = default);

    /// <summary>The version's reservation still waiting for the provider, if any (at most one, enforced by the database).</summary>
    Task<ContentVideoRow?> FindPendingReservationAsync(Guid versionId, CancellationToken cancellationToken = default);

    Task<ContentVideoRow?> GetAsync(Guid videoId, CancellationToken cancellationToken = default);

    /// <summary>Applies a status change (idempotent; a final status never changes) and answers the status before and after.</summary>
    Task<VideoStatusTransition> RecordStatusAsync(VideoStatusChange change, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>Links <paramref name="videoId"/> as the Draft's video, replacing any earlier link, and moves the Draft's token.</summary>
    Task LinkAsync(Guid versionId, Guid videoId, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>Removes the Draft's video link and moves the Draft's token; <c>false</c> when it had none.</summary>
    Task<bool> UnlinkAsync(Guid versionId, CancellationToken cancellationToken = default);

    /// <summary>The linked videos of the given versions, by version id.</summary>
    Task<IReadOnlyDictionary<Guid, ContentVideoRow>> ForVersionsAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken = default);
}

public sealed record NewContentVideo(
    Guid Id, Guid ItemId, Guid VersionId, Guid ClassId, long MaxBytes, int MaxDurationSeconds, Guid CreatedBy, DateTimeOffset CreatedAt);

public sealed record ContentVideoRow(
    Guid Id,
    Guid ItemId,
    Guid VersionId,
    string? ProviderVideoId,
    VideoStatus Status,
    VideoFailure? FailureCode,
    long MaxBytes,
    int MaxDurationSeconds,
    long? SizeBytes,
    int? DurationSeconds,
    DateTimeOffset? UploadExpiresAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset StatusChangedAt,
    DateTimeOffset? ReadyAt)
{
    /// <summary>Whether the status can still change (the provider has not finished).</summary>
    public bool IsPending => Status is VideoStatus.Reserved or VideoStatus.AwaitingUpload or VideoStatus.Processing;
}

/// <summary>
/// A requested status change. The database may turn a <see cref="VideoStatus.Processing"/> or
/// <see cref="VideoStatus.Ready"/> report into <see cref="VideoStatus.Failed"/> when the size or duration is over the
/// reservation's limits.
/// </summary>
public sealed record VideoStatusChange(
    Guid VideoId,
    VideoStatus Status,
    string? ProviderVideoId = null,
    DateTimeOffset? UploadExpiresAt = null,
    long? SizeBytes = null,
    int? DurationSeconds = null,
    VideoFailure? Failure = null);

/// <summary>The status before and after a change (equal when nothing changed).</summary>
public sealed record VideoStatusTransition(VideoStatus From, VideoStatus To, VideoFailure? Failure)
{
    public bool Changed => From != To;
}
