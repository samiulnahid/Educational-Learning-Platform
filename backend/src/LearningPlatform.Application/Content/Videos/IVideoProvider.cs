namespace LearningPlatform.Application.Content.Videos;

/// <summary>
/// L3.1: the video provider behind one purpose-built interface (Decision I3). Provider-specific code (the development
/// fake now, Cloudflare Stream in L3.2) lives in Infrastructure only. The provider assigns the video id; the browser
/// uploads straight to the provider's one-time address, so video bytes never pass through the API in production.
/// Every method throws <see cref="VideoProviderUnavailableException"/> when the provider cannot be reached or is not
/// configured; nothing else about the failure is exposed.
/// </summary>
public interface IVideoProvider
{
    /// <summary>
    /// Creates a provider video and a one-time resumable (tus) upload address for exactly <paramref name="sizeBytes"/>
    /// bytes, limited to <paramref name="limits"/> and playable only with a signed token. <paramref name="videoId"/> is
    /// our reservation id (given to the provider as the video's name, so an orphan can be traced). The upload address is
    /// a short-lived credential: it is returned to the author once and never stored, logged or audited.
    /// </summary>
    Task<VideoUploadTicket> CreateUploadAsync(Guid videoId, VideoUploadLimits limits, long sizeBytes, CancellationToken cancellationToken = default);

    /// <summary>The provider's current state of a video.</summary>
    Task<VideoProviderStatus> GetStatusAsync(string providerVideoId, CancellationToken cancellationToken = default);

    /// <summary>
    /// A short-lived signed address to watch a ready video, created server-side only after the caller's authorization:
    /// the staff (reviewer) preview, and (L3.2b-1, decision P1) a Student's playback of a published video lesson. Signing
    /// keys (self-signed tokens) are a later batch. The address is a credential: never stored, logged or audited.
    /// </summary>
    Task<VideoPreviewTicket> CreatePreviewAsync(string providerVideoId, TimeSpan lifetime, CancellationToken cancellationToken = default);
}

/// <summary>
/// L3.1, owner decision D3 (2026-12-18): the upload limits, configurable (section <c>Video</c>) with 2 GB
/// (2,147,483,648 bytes) and 60 minutes as defaults. A reservation keeps the limits it was made with.
/// </summary>
public sealed record VideoUploadLimits(long MaxBytes, int MaxDurationSeconds)
{
    public const long DefaultMaxBytes = 2L * 1024 * 1024 * 1024;
    public const int DefaultMaxDurationSeconds = 60 * 60;

    /// <summary>The configurable range: 1 MB to 30 GB.</summary>
    public const long MinBytes = 1024 * 1024;
    public const long UpperBytes = 30L * 1024 * 1024 * 1024;

    /// <summary>The configurable range: 1 minute to 6 hours.</summary>
    public const int MinDurationSeconds = 60;
    public const int UpperDurationSeconds = 6 * 60 * 60;

    public static VideoUploadLimits Default { get; } = new(DefaultMaxBytes, DefaultMaxDurationSeconds);

    public bool IsValid =>
        MaxBytes is >= MinBytes and <= UpperBytes && MaxDurationSeconds is >= MinDurationSeconds and <= UpperDurationSeconds;
}

/// <summary>
/// A provider video and its one-time resumable upload address (tus 1.0.0: <c>HEAD</c>, then <c>PATCH</c>), created for
/// the reserved size. A relative address is this API's own (the development fake provider).
/// </summary>
public sealed record VideoUploadTicket(string ProviderVideoId, string UploadUrl, DateTimeOffset ExpiresAt);

/// <summary>What the provider reports about a video.</summary>
public enum VideoProviderState
{
    /// <summary>Nothing was uploaded yet.</summary>
    AwaitingUpload,

    /// <summary>The upload arrived and is being processed.</summary>
    Processing,

    /// <summary>Playable; the size and duration are known.</summary>
    Ready,

    /// <summary>The provider could not process it.</summary>
    Failed,

    /// <summary>
    /// The provider does not know the video (deleted, or the upload address expired unused). A pending video becomes
    /// Failed (Missing) only once its upload address has expired plus <see cref="ContentVideoHandlers.MissingGrace"/>.
    /// </summary>
    Missing,
}

/// <summary>The provider's report: the size and duration once known.</summary>
public sealed record VideoProviderStatus(VideoProviderState State, long? SizeBytes = null, int? DurationSeconds = null);

/// <summary>
/// A staff preview or (L3.2b-1) Student playback address. <c>Provider</c> names the provider (<c>Fake</c> in development
/// and tests), so the interface knows whether the address can be opened or is a placeholder.
/// </summary>
public sealed record VideoPreviewTicket(string Provider, string Url, DateTimeOffset ExpiresAt);

/// <summary>
/// Why a provider operation failed (L3.2a B2, owner decision D3): a fixed, detail-free category for diagnostics. It never
/// carries a response body, address, token or credential; the API answers every category the same way (503).
/// </summary>
public enum VideoProviderFailure
{
    /// <summary>Not classified.</summary>
    Unknown,

    /// <summary>No provider is configured.</summary>
    NotConfigured,

    /// <summary>The credential was refused (HTTP 401 or 403): a wrong or wrongly scoped token, or a wrong account.</summary>
    Unauthorized,

    /// <summary>The provider's rate limit was reached (HTTP 429).</summary>
    RateLimited,

    /// <summary>The provider failed (HTTP 5xx).</summary>
    ServerError,

    /// <summary>Another unexpected HTTP status.</summary>
    UnexpectedStatus,

    /// <summary>The connection failed.</summary>
    Network,

    /// <summary>The call did not complete in time.</summary>
    Timeout,

    /// <summary>The answer was not the expected document.</summary>
    MalformedResponse,

    /// <summary>The answer named a state this application does not handle (for example a live stream).</summary>
    UnexpectedState,

    /// <summary>The stored provider id is not a valid provider id (the request was not sent).</summary>
    InvalidVideoId,
}

/// <summary>
/// The provider is not configured or could not be reached; answered as 503 without details. <see cref="Failure"/> is
/// the detail-free category the Worker logs (D3); the message is fixed.
/// </summary>
public sealed class VideoProviderUnavailableException : Exception
{
    public VideoProviderUnavailableException()
        : base("The video provider is not available.")
    {
    }

    public VideoProviderUnavailableException(VideoProviderFailure failure)
        : base("The video provider is not available.")
    {
        Failure = failure;
    }

    public VideoProviderUnavailableException(string message)
        : base(message)
    {
    }

    public VideoProviderUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public VideoProviderFailure Failure { get; }
}
