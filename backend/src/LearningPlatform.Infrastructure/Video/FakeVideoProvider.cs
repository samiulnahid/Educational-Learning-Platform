using System.Collections.Concurrent;
using System.Security.Cryptography;
using LearningPlatform.Application.Content.Videos;

namespace LearningPlatform.Infrastructure.Video;

/// <summary>
/// L3.1: the in-memory video provider for development and automated tests only (<see cref="VideoOptions"/> refuses it in
/// any other environment). It behaves like a direct-upload provider: a reservation gets a provider id and a one-time,
/// unguessable upload address; the upload starts "processing", which ends Ready after <c>ProcessingSeconds</c> with the
/// configured duration. L3.2a (owner approval 2026-12-19): the upload is resumable (tus 1.0.0, as with Cloudflare
/// Stream), at <c>/api/v1/content/video-uploads/fake/{token}</c>: <c>HEAD</c> answers the offset, <c>PATCH</c> appends
/// (bytes are counted, none kept), with Cloudflare's chunk rules (<see cref="MinChunkBytes"/>, <see cref="ChunkMultiple"/>,
/// one chunk size per upload), so development and the end-to-end tests run the same browser upload as production. Nothing is persisted (a restart forgets every video: they then report
/// <see cref="VideoProviderState.Missing"/>) and nothing leaves the process. Tests drive it with the methods below.
/// </summary>
public sealed class FakeVideoProvider(FakeVideoProviderOptions options, TimeProvider timeProvider) : IVideoProvider
{
    public const string Name = "Fake";

    /// <summary>The path of the development upload endpoint; the token follows.</summary>
    public const string UploadPath = "/api/v1/content/video-uploads/fake/";

    /// <summary>Cloudflare Stream's smallest chunk (5 MiB), except for the last chunk of an upload.</summary>
    public const long MinChunkBytes = 5_242_880;

    /// <summary>Cloudflare Stream's chunks are whole multiples of 256 KiB, except for the last chunk of an upload.</summary>
    public const long ChunkMultiple = 262_144;

    private readonly ConcurrentDictionary<string, FakeVideo> _videos = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _uploadTokens = new(StringComparer.Ordinal);

    /// <summary>Test hook: while <c>true</c>, every call fails as if the provider were down.</summary>
    public bool Unavailable { get; set; }

    public Task<VideoUploadTicket> CreateUploadAsync(Guid videoId, VideoUploadLimits limits, long sizeBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizeBytes);
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfUnavailable();
        var providerVideoId = "fake-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var expiresAt = timeProvider.GetUtcNow().AddSeconds(options.UploadLifetimeSeconds);
        _videos[providerVideoId] = new FakeVideo(videoId, providerVideoId, limits, sizeBytes, expiresAt);
        _uploadTokens[token] = providerVideoId;
        return Task.FromResult(new VideoUploadTicket(providerVideoId, UploadPath + token, expiresAt));
    }

    public Task<VideoProviderStatus> GetStatusAsync(string providerVideoId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfUnavailable();
        if (!_videos.TryGetValue(providerVideoId, out var video))
        {
            return Task.FromResult(new VideoProviderStatus(VideoProviderState.Missing));
        }

        lock (video)
        {
            var now = timeProvider.GetUtcNow();
            if (video.State == VideoProviderState.AwaitingUpload && now >= video.UploadExpiresAt)
            {
                return Task.FromResult(new VideoProviderStatus(VideoProviderState.Missing));
            }

            if (video.State == VideoProviderState.Processing && video.ReadyAt is { } readyAt && now >= readyAt)
            {
                video.State = VideoProviderState.Ready;
            }

            return Task.FromResult(new VideoProviderStatus(
                video.State,
                video.SizeBytes,
                video.State == VideoProviderState.Ready ? video.DurationSeconds : null));
        }
    }

    public Task<VideoPreviewTicket> CreatePreviewAsync(string providerVideoId, TimeSpan lifetime, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfUnavailable();
        if (!_videos.ContainsKey(providerVideoId))
        {
            throw new VideoProviderUnavailableException("The fake provider does not know this video.");
        }

        // Nothing to play: an opaque address the admin interface shows as a placeholder.
        var url = "fake://preview/" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        return Task.FromResult(new VideoPreviewTicket(Name, url, timeProvider.GetUtcNow().Add(lifetime)));
    }

    /// <summary>
    /// The tus state of an upload address (<c>HEAD</c>): the bytes received so far and the reserved length; <c>null</c>
    /// for an unknown, spent or expired address, or while the provider is down.
    /// </summary>
    public FakeUploadState? UploadState(string token)
    {
        if (Unavailable || !_uploadTokens.TryGetValue(token, out var providerVideoId) || !_videos.TryGetValue(providerVideoId, out var video))
        {
            return null;
        }

        lock (video)
        {
            return video.State == VideoProviderState.AwaitingUpload && timeProvider.GetUtcNow() < video.UploadExpiresAt
                ? new FakeUploadState(video.ReceivedBytes, video.UploadLength)
                : null;
        }
    }

    /// <summary>
    /// Records a <c>PATCH</c> of <paramref name="count"/> bytes at <paramref name="offset"/>. The offset must be the bytes
    /// received so far; a chunk that does not end the upload must follow Cloudflare's rules (at least
    /// <see cref="MinChunkBytes"/>, a multiple of <see cref="ChunkMultiple"/>, the same size as the upload's first chunk);
    /// no chunk may go past the reserved length. The last byte spends the token and starts processing.
    /// </summary>
    public FakeAppendResult Append(string token, long offset, long count)
    {
        if (Unavailable || !_uploadTokens.TryGetValue(token, out var providerVideoId) || !_videos.TryGetValue(providerVideoId, out var video))
        {
            return FakeAppendResult.NotFound;
        }

        lock (video)
        {
            var now = timeProvider.GetUtcNow();
            if (video.State != VideoProviderState.AwaitingUpload || now >= video.UploadExpiresAt)
            {
                return FakeAppendResult.NotFound;
            }

            if (offset != video.ReceivedBytes)
            {
                return FakeAppendResult.OffsetMismatch;
            }

            var end = offset + count;
            if (count <= 0 || end > video.UploadLength)
            {
                return FakeAppendResult.InvalidChunk;
            }

            if (end < video.UploadLength
                && (count < MinChunkBytes || count % ChunkMultiple != 0 || (video.ChunkBytes is { } first && first != count)))
            {
                return FakeAppendResult.InvalidChunk;
            }

            video.ChunkBytes ??= count;
            video.ReceivedBytes = end;
            if (end < video.UploadLength)
            {
                return FakeAppendResult.Appended;
            }

            _uploadTokens.TryRemove(token, out _);
            video.State = VideoProviderState.Processing;
            video.SizeBytes = video.UploadLength;
            video.DurationSeconds = options.DurationSeconds;
            video.ReadyAt = now.AddSeconds(options.ProcessingSeconds);
            return FakeAppendResult.Completed;
        }
    }

    // ---- Test hooks (the provider ids are found through our reservation ids; the API never exposes them) ----

    /// <summary>The provider id created for our reservation <paramref name="videoId"/>, if any.</summary>
    public string? ProviderIdOf(Guid videoId) =>
        _videos.Values.FirstOrDefault(video => video.VideoId == videoId)?.ProviderVideoId;

    /// <summary>The upload token of a video still awaiting its upload.</summary>
    public string? UploadTokenOf(Guid videoId) =>
        ProviderIdOf(videoId) is { } id ? _uploadTokens.FirstOrDefault(pair => pair.Value == id).Key : null;

    /// <summary>Sets what the provider reports for our reservation's video.</summary>
    public void Report(Guid videoId, VideoProviderState state, long? sizeBytes = null, int? durationSeconds = null)
    {
        var video = _videos.Values.First(candidate => candidate.VideoId == videoId);
        lock (video)
        {
            video.State = state;
            video.SizeBytes = sizeBytes;
            video.DurationSeconds = durationSeconds;
            video.ReadyAt = null;
        }
    }

    private void ThrowIfUnavailable()
    {
        if (Unavailable)
        {
            throw new VideoProviderUnavailableException(VideoProviderFailure.ServerError);
        }
    }

    private sealed class FakeVideo(Guid videoId, string providerVideoId, VideoUploadLimits limits, long uploadLength, DateTimeOffset uploadExpiresAt)
    {
        public Guid VideoId { get; } = videoId;

        public string ProviderVideoId { get; } = providerVideoId;

        public VideoUploadLimits Limits { get; } = limits;

        public DateTimeOffset UploadExpiresAt { get; } = uploadExpiresAt;

        public long UploadLength { get; } = uploadLength;

        public long ReceivedBytes { get; set; }

        public long? ChunkBytes { get; set; }

        public VideoProviderState State { get; set; } = VideoProviderState.AwaitingUpload;

        public long? SizeBytes { get; set; }

        public int? DurationSeconds { get; set; }

        public DateTimeOffset? ReadyAt { get; set; }
    }
}

/// <summary>The tus state of a fake upload address: the bytes received so far and the reserved length.</summary>
public sealed record FakeUploadState(long Offset, long Length);

/// <summary>The outcome of a fake tus <c>PATCH</c>.</summary>
public enum FakeAppendResult
{
    /// <summary>The chunk was recorded; more is expected.</summary>
    Appended,

    /// <summary>The last chunk arrived: the video is processing and the address is spent.</summary>
    Completed,

    /// <summary>Unknown, spent or expired address, or the provider is down.</summary>
    NotFound,

    /// <summary>The client's offset is not the bytes received so far.</summary>
    OffsetMismatch,

    /// <summary>Empty, past the reserved length, or against the chunk rules.</summary>
    InvalidChunk,
}
