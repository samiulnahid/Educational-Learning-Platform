using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LearningPlatform.Application.Content.Videos;

namespace LearningPlatform.Infrastructure.Video;

/// <summary>
/// L3.2a: Cloudflare Stream behind <see cref="IVideoProvider"/> (design: content-governance.md §15; Cloudflare's
/// documentation verified 2026-12-19). Plain HTTPS calls to the Cloudflare API with one shared <see cref="HttpClient"/>
/// (decision A10; no SDK):
/// <list type="bullet">
/// <item><b>Upload</b> (A1): <c>POST /accounts/{id}/stream?direct_user=true</c> creates a resumable (tus) direct creator
/// upload for the exact file length, with <c>Upload-Metadata</c> <c>maxDurationSeconds</c>, <c>expiry</c>,
/// <c>requiresignedurls</c> (A8: no video is ever publicly playable) and <c>name</c> (our reservation id, so an orphan
/// can be traced). The one-time upload address is the <c>Location</c> header, the video id the <c>stream-media-id</c>
/// header (never parsed from the address).</item>
/// <item><b>Status</b>: <c>GET /accounts/{id}/stream/{uid}</c>; <c>pendingupload</c> → awaiting upload;
/// <c>downloading</c>, <c>queued</c>, <c>inprogress</c> → processing; <c>ready</c> with <c>readyToStream</c> and a known
/// duration → ready; <c>error</c> → failed; 404 → missing. Anything else fails closed.</item>
/// <item><b>Staff preview</b> (A8): <c>POST /accounts/{id}/stream/{uid}/token</c> (Cloudflare's low-volume token flow)
/// returns a signed token, used as <c>https://customer-{code}.cloudflarestream.com/{token}/iframe</c>.</item>
/// </list>
/// Every failure (an HTTP error, 429, a timeout, an unexpected answer) is a <see cref="VideoProviderUnavailableException"/>
/// with a fixed message and a detail-free <see cref="VideoProviderFailure"/> category (L3.2a B2, D3): no response body,
/// address, token or credential ever reaches an exception or a log.
/// </summary>
public sealed partial class CloudflareStreamVideoProvider(
    CloudflareStreamOptions options, CloudflareStreamTransport transport, TimeProvider timeProvider) : IVideoProvider
{
    public const string Name = "CloudflareStream";

    private const string TusVersion = "1.0.0";

    public async Task<VideoUploadTicket> CreateUploadAsync(Guid videoId, VideoUploadLimits limits, long sizeBytes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizeBytes);
        // Whole seconds: the expiry is sent to Cloudflare as an ISO 8601 time without fractions.
        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(timeProvider.GetUtcNow().ToUnixTimeSeconds()).AddSeconds(options.UploadLifetimeSeconds);

        using var request = new HttpRequestMessage(HttpMethod.Post, AccountPath("stream?direct_user=true"));
        request.Headers.TryAddWithoutValidation("Tus-Resumable", TusVersion);
        request.Headers.TryAddWithoutValidation("Upload-Length", sizeBytes.ToString(CultureInfo.InvariantCulture));
        request.Headers.TryAddWithoutValidation("Upload-Metadata", UploadMetadata(videoId, limits, expiresAt));
        request.Content = new ByteArrayContent([]);

        using var response = await SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw Unavailable(FailureOf(response.StatusCode));
        }

        if (response.Headers.Location is not { IsAbsoluteUri: true } location
            || location.Scheme != Uri.UriSchemeHttps
            || !response.Headers.TryGetValues("stream-media-id", out var ids)
            || ids.ToArray() is not [var providerVideoId]
            || !IsVideoId(providerVideoId))
        {
            throw Unavailable(VideoProviderFailure.MalformedResponse);
        }

        return new VideoUploadTicket(providerVideoId, location.AbsoluteUri, expiresAt);
    }

    public async Task<VideoProviderStatus> GetStatusAsync(string providerVideoId, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, AccountPath("stream/" + RequireVideoId(providerVideoId)));
        using var response = await SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return new VideoProviderStatus(VideoProviderState.Missing);
        }

        using var document = await ReadResultAsync(response, cancellationToken);
        return StatusOf(document.RootElement.GetProperty("result"));
    }

    public async Task<VideoPreviewTicket> CreatePreviewAsync(string providerVideoId, TimeSpan lifetime, CancellationToken cancellationToken = default)
    {
        var expiresAt = timeProvider.GetUtcNow().Add(lifetime);
        using var request = new HttpRequestMessage(HttpMethod.Post, AccountPath("stream/" + RequireVideoId(providerVideoId) + "/token"))
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { exp = expiresAt.ToUnixTimeSeconds() }), Encoding.UTF8, "application/json"),
        };
        using var response = await SendAsync(request, cancellationToken);
        using var document = await ReadResultAsync(response, cancellationToken);
        if (!document.RootElement.GetProperty("result").TryGetProperty("token", out var tokenElement)
            || tokenElement.ValueKind != JsonValueKind.String
            || tokenElement.GetString() is not { } token
            || !TokenPattern().IsMatch(token))
        {
            throw Unavailable(VideoProviderFailure.MalformedResponse);
        }

        return new VideoPreviewTicket(Name, $"https://customer-{options.CustomerCode}.cloudflarestream.com/{token}/iframe", expiresAt);
    }

    /// <summary>What a Cloudflare video object (<c>result</c>) means for us; an unknown state fails closed.</summary>
    internal static VideoProviderStatus StatusOf(JsonElement video)
    {
        if (video.ValueKind != JsonValueKind.Object
            || !video.TryGetProperty("status", out var status)
            || status.ValueKind != JsonValueKind.Object
            || !status.TryGetProperty("state", out var stateElement)
            || stateElement.ValueKind != JsonValueKind.String)
        {
            throw Unavailable(VideoProviderFailure.MalformedResponse);
        }

        var size = video.TryGetProperty("size", out var sizeElement) && sizeElement.ValueKind == JsonValueKind.Number
                   && sizeElement.TryGetInt64(out var bytes) && bytes > 0
            ? bytes
            : (long?)null;
        var duration = video.TryGetProperty("duration", out var durationElement) && durationElement.ValueKind == JsonValueKind.Number
                       && durationElement.TryGetDouble(out var seconds) && seconds > 0 && seconds <= int.MaxValue
            ? (int)Math.Ceiling(seconds)
            : (int?)null;
        var readyToStream = video.TryGetProperty("readyToStream", out var readyElement) && readyElement.ValueKind == JsonValueKind.True;

        return stateElement.GetString() switch
        {
            "pendingupload" => new VideoProviderStatus(VideoProviderState.AwaitingUpload),
            "downloading" or "queued" or "inprogress" => new VideoProviderStatus(VideoProviderState.Processing, size),
            // Ready only when playable with a known duration and size; until then it is still processing.
            "ready" when readyToStream && duration is not null && size is not null =>
                new VideoProviderStatus(VideoProviderState.Ready, size, duration),
            "ready" => new VideoProviderStatus(VideoProviderState.Processing, size),
            "error" => new VideoProviderStatus(VideoProviderState.Failed),
            _ => throw Unavailable(VideoProviderFailure.UnexpectedState),
        };
    }

    /// <summary>
    /// The tus <c>Upload-Metadata</c> header: <c>key base64(value)</c> pairs joined by commas, and the bare flag
    /// <c>requiresignedurls</c> (Cloudflare's documented format and key spelling).
    /// </summary>
    internal static string UploadMetadata(Guid videoId, VideoUploadLimits limits, DateTimeOffset expiresAt) =>
        string.Join(
            ',',
            "maxDurationSeconds " + Base64(limits.MaxDurationSeconds.ToString(CultureInfo.InvariantCulture)),
            "expiry " + Base64(expiresAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)),
            "name " + Base64(videoId.ToString("D")),
            "requiresignedurls");

    private static string Base64(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value));

    private Uri AccountPath(string relative) =>
        new(CloudflareStreamTransport.ApiBase, "accounts/" + options.AccountId + "/" + relative);

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiToken);
        try
        {
            return await transport.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (HttpRequestException)
        {
            throw Unavailable(VideoProviderFailure.Network);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient's own timeout.
            throw Unavailable(VideoProviderFailure.Timeout);
        }
    }

    /// <summary>The <c>{ success, result }</c> envelope of a successful answer; anything else fails closed.</summary>
    private static async Task<JsonDocument> ReadResultAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw Unavailable(FailureOf(response.StatusCode));
        }

        JsonDocument document;
        try
        {
            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            document = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or IOException or HttpRequestException)
        {
            throw Unavailable(VideoProviderFailure.MalformedResponse);
        }

        if (document.RootElement.ValueKind != JsonValueKind.Object
            || !document.RootElement.TryGetProperty("success", out var success)
            || success.ValueKind != JsonValueKind.True
            || !document.RootElement.TryGetProperty("result", out var result)
            || result.ValueKind != JsonValueKind.Object)
        {
            document.Dispose();
            throw Unavailable(VideoProviderFailure.MalformedResponse);
        }

        return document;
    }

    private static string RequireVideoId(string providerVideoId) =>
        IsVideoId(providerVideoId) ? providerVideoId : throw Unavailable(VideoProviderFailure.InvalidVideoId);

    private static bool IsVideoId(string value) => VideoIdPattern().IsMatch(value);

    private static VideoProviderUnavailableException Unavailable(VideoProviderFailure failure) => new(failure);

    /// <summary>The category of an unsuccessful HTTP status (never its body).</summary>
    internal static VideoProviderFailure FailureOf(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => VideoProviderFailure.Unauthorized,
        HttpStatusCode.TooManyRequests => VideoProviderFailure.RateLimited,
        >= HttpStatusCode.InternalServerError => VideoProviderFailure.ServerError,
        _ => VideoProviderFailure.UnexpectedStatus,
    };

    /// <summary>The same rule as the database's <c>ck_videos_provider_video_id</c>.</summary>
    [GeneratedRegex("^[A-Za-z0-9_-]{1,100}$", RegexOptions.CultureInvariant)]
    private static partial Regex VideoIdPattern();

    /// <summary>A signed token (a JWT): URL-safe characters and dots only, so it is safe in the address path.</summary>
    [GeneratedRegex("^[A-Za-z0-9_.-]{1,4096}$", RegexOptions.CultureInvariant)]
    private static partial Regex TokenPattern();
}

/// <summary>
/// The one shared <see cref="HttpClient"/> of the Cloudflare Stream provider (decision A10): created once per process over
/// a <see cref="SocketsHttpHandler"/> with a pooled-connection lifetime (DNS changes are picked up). Tests register their
/// own instance over a stub handler.
/// </summary>
public sealed class CloudflareStreamTransport(HttpMessageHandler handler)
{
    /// <summary>The Cloudflare API base address.</summary>
    public static readonly Uri ApiBase = new("https://api.cloudflare.com/client/v4/");

    private static readonly Lazy<CloudflareStreamTransport> Shared = new(() => new CloudflareStreamTransport(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectTimeout = TimeSpan.FromSeconds(10),
        AllowAutoRedirect = false,
    }));

    /// <summary>The process-wide transport.</summary>
    public static CloudflareStreamTransport Default => Shared.Value;

    public HttpClient Client { get; } = new(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(30) };
}
