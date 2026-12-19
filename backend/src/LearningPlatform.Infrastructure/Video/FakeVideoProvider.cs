using System.Collections.Concurrent;
using System.Security.Cryptography;
using LearningPlatform.Application.Content.Videos;

namespace LearningPlatform.Infrastructure.Video;

/// <summary>
/// L3.1: the in-memory video provider for development and automated tests only (<see cref="VideoOptions"/> refuses it in
/// any other environment). It behaves like a direct-upload provider: a reservation gets a provider id and a one-time,
/// unguessable upload address; the upload (development: <c>POST /api/v1/content/video-uploads/fake/{token}</c>, which
/// counts the bytes and keeps none) starts "processing", which ends Ready after <c>ProcessingSeconds</c> with the
/// configured duration. Nothing is persisted (a restart forgets every video: they then report
/// <see cref="VideoProviderState.Missing"/>) and nothing leaves the process. Tests drive it with the methods below.
/// </summary>
public sealed class FakeVideoProvider(FakeVideoProviderOptions options, TimeProvider timeProvider) : IVideoProvider
{
    public const string Name = "Fake";

    /// <summary>The path of the development upload endpoint; the token follows.</summary>
    public const string UploadPath = "/api/v1/content/video-uploads/fake/";

    private readonly ConcurrentDictionary<string, FakeVideo> _videos = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _uploadTokens = new(StringComparer.Ordinal);

    /// <summary>Test hook: while <c>true</c>, every call fails as if the provider were down.</summary>
    public bool Unavailable { get; set; }

    public Task<VideoUploadTicket> CreateUploadAsync(Guid videoId, VideoUploadLimits limits, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(limits);
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfUnavailable();
        var providerVideoId = "fake-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var expiresAt = timeProvider.GetUtcNow().AddSeconds(options.UploadLifetimeSeconds);
        _videos[providerVideoId] = new FakeVideo(videoId, providerVideoId, limits, expiresAt);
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

    /// <summary>The largest body the upload endpoint reads for a token (one byte over the limit, to detect it).</summary>
    public long? UploadReadLimit(string token) =>
        _uploadTokens.TryGetValue(token, out var id) && _videos.TryGetValue(id, out var video) ? video.Limits.MaxBytes + 1 : null;

    /// <summary>
    /// The development upload endpoint received <paramref name="sizeBytes"/> bytes for <paramref name="token"/>:
    /// <c>true</c> once per token while its address is valid (the token is then spent).
    /// </summary>
    public bool AcceptUpload(string token, long sizeBytes)
    {
        if (Unavailable || !_uploadTokens.TryRemove(token, out var providerVideoId) || !_videos.TryGetValue(providerVideoId, out var video))
        {
            return false;
        }

        lock (video)
        {
            var now = timeProvider.GetUtcNow();
            if (video.State != VideoProviderState.AwaitingUpload || now >= video.UploadExpiresAt)
            {
                return false;
            }

            video.State = VideoProviderState.Processing;
            video.SizeBytes = sizeBytes;
            video.DurationSeconds = options.DurationSeconds;
            video.ReadyAt = now.AddSeconds(options.ProcessingSeconds);
            return true;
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
            throw new VideoProviderUnavailableException();
        }
    }

    private sealed class FakeVideo(Guid videoId, string providerVideoId, VideoUploadLimits limits, DateTimeOffset uploadExpiresAt)
    {
        public Guid VideoId { get; } = videoId;

        public string ProviderVideoId { get; } = providerVideoId;

        public VideoUploadLimits Limits { get; } = limits;

        public DateTimeOffset UploadExpiresAt { get; } = uploadExpiresAt;

        public VideoProviderState State { get; set; } = VideoProviderState.AwaitingUpload;

        public long? SizeBytes { get; set; }

        public int? DurationSeconds { get; set; }

        public DateTimeOffset? ReadyAt { get; set; }
    }
}
