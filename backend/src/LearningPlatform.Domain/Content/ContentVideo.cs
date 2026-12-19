namespace LearningPlatform.Domain.Content;

/// <summary>
/// L3.1: the processing state of one provider video (<c>content.videos</c>). Stored as text. A reservation starts as
/// <see cref="Reserved"/> (before the provider is asked), then <see cref="AwaitingUpload"/> (the provider id is known and
/// the upload address was handed out), <see cref="Processing"/>, and ends <see cref="Ready"/> or <see cref="Failed"/>;
/// a reservation that was never attached to its Draft ends <see cref="Abandoned"/>. The last three are final. The
/// database enforces the transitions.
/// </summary>
public enum VideoStatus
{
    Reserved,
    AwaitingUpload,
    Processing,
    Ready,
    Failed,
    Abandoned,
}

/// <summary>L3.1: why a video failed or was abandoned (language-neutral; stored as text).</summary>
public enum VideoFailure
{
    /// <summary>The provider reported a processing error.</summary>
    ProviderError,

    /// <summary>The uploaded file is larger than the reservation's limit.</summary>
    TooLarge,

    /// <summary>The video is longer than the reservation's limit.</summary>
    TooLong,

    /// <summary>The provider no longer knows the video (deleted or expired before an upload).</summary>
    Missing,

    /// <summary>The reservation was not attached: the provider could not be asked, or the Draft changed meanwhile.</summary>
    NotAttached,
}

/// <summary>
/// L3.1: one provider video, reserved for a Draft version of a <see cref="ContentType.Video"/> item. The provider id is
/// assigned by the server from the provider's answer, never taken from a browser. The limits are the configured ones at
/// reservation time. A video row is never deleted (L3.2 deletes the provider's copy of unattached or replaced videos and
/// records it).
/// </summary>
public sealed class ContentVideo
{
    private ContentVideo()
    {
    }

    public Guid Id { get; private set; }

    public Guid ItemId { get; private set; }

    /// <summary>The Draft the reservation was made for (a later version may link the same video).</summary>
    public Guid VersionId { get; private set; }

    public Guid ClassId { get; private set; }

    public string? ProviderVideoId { get; private set; }

    public VideoStatus Status { get; private set; }

    public VideoFailure? FailureCode { get; private set; }

    public long MaxBytes { get; private set; }

    public int MaxDurationSeconds { get; private set; }

    public long? SizeBytes { get; private set; }

    public int? DurationSeconds { get; private set; }

    public DateTimeOffset? UploadExpiresAt { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset StatusChangedAt { get; private set; }

    public DateTimeOffset? ReadyAt { get; private set; }
}

/// <summary>
/// L3.1: the video of one version of a <see cref="ContentType.Video"/> item (<c>content.version_videos</c>). Changes only
/// while the version is a Draft; a new version links its source's video.
/// </summary>
public sealed class ContentVersionVideo
{
    private ContentVersionVideo()
    {
    }

    public Guid VersionId { get; private set; }

    public Guid VideoId { get; private set; }

    public DateTimeOffset LinkedAt { get; private set; }
}
