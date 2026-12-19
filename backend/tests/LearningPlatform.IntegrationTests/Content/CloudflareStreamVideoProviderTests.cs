using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using LearningPlatform.Application.Content.Videos;
using LearningPlatform.Infrastructure.Video;

namespace LearningPlatform.IntegrationTests.Content;

/// <summary>
/// L3.2a: the Cloudflare Stream provider against a stub HTTP handler (no Cloudflare account, no network). It checks the
/// documented request contract (verified 2026-12-19: the tus direct creator upload with <c>Upload-Length</c> and
/// <c>Upload-Metadata</c>, the video details, the signed token), the status mapping, and that every unexpected answer
/// fails closed without the token, the upload address or a response body in the exception.
/// </summary>
public sealed class CloudflareStreamVideoProviderTests
{
    private const string Account = "0123456789abcdef0123456789abcdef";
    private const string ApiToken = "stub-api-token-NEVER-REPEATED-0123456789";
    private const string CustomerCode = "abc123xyz";
    private const string MediaId = "ea95132c15732412d22c1476fa83f27a";
    private const string UploadAddress = "https://upload.stub.example/tus/ea95132c15732412d22c1476fa83f27a?tusv2=true";
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 10, 15, 30, 500, TimeSpan.Zero);

    // ---------------------------------------------------------------- upload (A1, A8)

    [Fact]
    public async Task CreateUpload_SendsTheDocumentedTusCreationRequest_AndReturnsTheLocationAndMediaId()
    {
        var stub = new StubHandler(_ => Created(UploadAddress, MediaId));
        var videoId = Guid.NewGuid();

        var ticket = await Provider(stub).CreateUploadAsync(videoId, new VideoUploadLimits(VideoUploadLimits.DefaultMaxBytes, 3600), 123_456_789);

        var request = Assert.Single(stub.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal($"https://api.cloudflare.com/client/v4/accounts/{Account}/stream?direct_user=true", request.Uri);
        Assert.Equal("Bearer " + ApiToken, request.Header("Authorization"));
        Assert.Equal("1.0.0", request.Header("Tus-Resumable"));
        Assert.Equal("123456789", request.Header("Upload-Length"));
        Assert.Empty(request.Body);

        // Whole seconds, sent as UTC ISO 8601 without fractions.
        var expiry = new DateTimeOffset(2026, 12, 19, 11, 15, 30, TimeSpan.Zero);
        var metadata = Metadata(request.Header("Upload-Metadata")!);
        Assert.Equal("3600", metadata["maxDurationSeconds"]);
        Assert.Equal("2026-12-19T11:15:30Z", metadata["expiry"]);
        Assert.Equal(videoId.ToString("D"), metadata["name"]);
        Assert.Null(metadata["requiresignedurls"]); // a bare flag: signed URLs from the first upload (A8)
        Assert.Equal(4, metadata.Count);

        Assert.Equal((MediaId, UploadAddress, expiry), (ticket.ProviderVideoId, ticket.UploadUrl, ticket.ExpiresAt));
    }

    /// <summary>Each failure and its detail-free category (L3.2a B2, D3).</summary>
    public static TheoryData<string, VideoProviderFailure> CreateFailures => new()
    {
        { "401", VideoProviderFailure.Unauthorized },
        { "403", VideoProviderFailure.Unauthorized },
        { "404", VideoProviderFailure.UnexpectedStatus },
        { "429", VideoProviderFailure.RateLimited },
        { "500", VideoProviderFailure.ServerError },
        { "503", VideoProviderFailure.ServerError },
        { "no-location", VideoProviderFailure.MalformedResponse },
        { "http-location", VideoProviderFailure.MalformedResponse },
        { "relative-location", VideoProviderFailure.MalformedResponse },
        { "no-media-id", VideoProviderFailure.MalformedResponse },
        { "bad-media-id", VideoProviderFailure.MalformedResponse },
        { "two-media-ids", VideoProviderFailure.MalformedResponse },
        { "network", VideoProviderFailure.Network },
        { "timeout", VideoProviderFailure.Timeout },
    };

    [Theory]
    [MemberData(nameof(CreateFailures))]
    public async Task CreateUpload_AnyUnexpectedAnswer_FailsClosed_WithoutTheTokenOrAddress(string failure, VideoProviderFailure category)
    {
        var stub = new StubHandler(_ => failure switch
        {
            "no-location" => Created(null, MediaId),
            "http-location" => Created("http://upload.stub.example/tus/x", MediaId),
            "relative-location" => Created("/tus/x", MediaId),
            "no-media-id" => Created(UploadAddress),
            "bad-media-id" => Created(UploadAddress, "../../accounts"),
            "two-media-ids" => Created(UploadAddress, MediaId, MediaId),
            "network" => throw new HttpRequestException("connection refused " + ApiToken),
            "timeout" => throw new TaskCanceledException("timed out"),
            "429" => Status(HttpStatusCode.TooManyRequests, """{"success":false}""", retryAfter: true),
            _ => Status((HttpStatusCode)int.Parse(failure, CultureInfo.InvariantCulture), $$"""{"success":false,"errors":[{"message":"{{ApiToken}}"}]}"""),
        });

        var exception = await Assert.ThrowsAsync<VideoProviderUnavailableException>(
            () => Provider(stub).CreateUploadAsync(Guid.NewGuid(), VideoUploadLimits.Default, 10));

        AssertNoSecret(exception);
        Assert.Equal(category, exception.Failure);
    }

    // ---------------------------------------------------------------- status

    public static TheoryData<string, VideoProviderState, long?, int?> Reports => new()
    {
        { """{"status":{"state":"pendingupload"},"readyToStream":false,"duration":-1,"size":0}""", VideoProviderState.AwaitingUpload, null, null },
        { """{"status":{"state":"downloading"},"duration":-1}""", VideoProviderState.Processing, null, null },
        { """{"status":{"state":"queued"},"duration":-1,"size":5000}""", VideoProviderState.Processing, 5000, null },
        { """{"status":{"state":"inprogress","pctComplete":"39"},"duration":-1,"size":5000}""", VideoProviderState.Processing, 5000, null },
        { """{"status":{"state":"ready"},"readyToStream":true,"duration":612.4,"size":383631}""", VideoProviderState.Ready, 383631, 613 },
        // Not playable yet, or the duration still unknown: still processing.
        { """{"status":{"state":"ready"},"readyToStream":false,"duration":612.4,"size":383631}""", VideoProviderState.Processing, 383631, null },
        { """{"status":{"state":"ready"},"readyToStream":true,"duration":-1,"size":383631}""", VideoProviderState.Processing, 383631, null },
        { """{"status":{"state":"ready"},"readyToStream":true,"duration":10}""", VideoProviderState.Processing, null, null },
        { """{"status":{"state":"error","errorReasonCode":"ERR_DURATION_EXCEED_CONSTRAINT"},"duration":-1}""", VideoProviderState.Failed, null, null },
    };

    [Theory]
    [MemberData(nameof(Reports))]
    public async Task GetStatus_MapsCloudflareStates(string video, VideoProviderState state, long? size, int? duration)
    {
        var stub = new StubHandler(_ => Status(HttpStatusCode.OK, $$"""{"success":true,"errors":[],"messages":[],"result":{{video}}}"""));

        var status = await Provider(stub).GetStatusAsync(MediaId);

        Assert.Equal(new VideoProviderStatus(state, size, duration), status);
        var request = Assert.Single(stub.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal($"https://api.cloudflare.com/client/v4/accounts/{Account}/stream/{MediaId}", request.Uri);
        Assert.Equal("Bearer " + ApiToken, request.Header("Authorization"));
    }

    [Fact]
    public async Task GetStatus_NotFound_IsMissing() =>
        Assert.Equal(
            new VideoProviderStatus(VideoProviderState.Missing),
            await Provider(new StubHandler(_ => Status(HttpStatusCode.NotFound, """{"success":false}"""))).GetStatusAsync(MediaId));

    public static TheoryData<int, string, VideoProviderFailure> StatusFailures => new()
    {
        { 200, """{"success":true,"result":{"status":{"state":"live-inprogress"}}}""", VideoProviderFailure.UnexpectedState },
        { 200, """{"success":true,"result":{"status":{"state":"somethingnew"}}}""", VideoProviderFailure.UnexpectedState },
        { 200, """{"success":true,"result":{"status":{}}}""", VideoProviderFailure.MalformedResponse },
        { 200, """{"success":true,"result":{}}""", VideoProviderFailure.MalformedResponse },
        { 200, """{"success":false,"result":{"status":{"state":"ready"}}}""", VideoProviderFailure.MalformedResponse },
        { 200, """{"success":true}""", VideoProviderFailure.MalformedResponse },
        { 200, "not json", VideoProviderFailure.MalformedResponse },
        { 200, "[]", VideoProviderFailure.MalformedResponse },
        { 401, """{"success":false}""", VideoProviderFailure.Unauthorized },
        { 403, """{"success":false}""", VideoProviderFailure.Unauthorized },
        { 429, """{"success":false}""", VideoProviderFailure.RateLimited },
        { 500, "<html>error</html>", VideoProviderFailure.ServerError },
        { 502, """{"success":false}""", VideoProviderFailure.ServerError },
        { 409, """{"success":false}""", VideoProviderFailure.UnexpectedStatus },
    };

    [Theory]
    [MemberData(nameof(StatusFailures))]
    public async Task GetStatus_AnUnexpectedAnswer_FailsClosed(int code, string body, VideoProviderFailure category)
    {
        var exception = await Assert.ThrowsAsync<VideoProviderUnavailableException>(
            () => Provider(new StubHandler(_ => Status((HttpStatusCode)code, body))).GetStatusAsync(MediaId));
        AssertNoSecret(exception);
        Assert.Equal(category, exception.Failure);
    }

    [Theory]
    [InlineData("../other")]
    [InlineData("a/b")]
    [InlineData("")]
    public async Task GetStatus_AnInvalidVideoId_IsNeverSent(string providerVideoId)
    {
        var stub = new StubHandler(_ => Status(HttpStatusCode.OK, "{}"));
        var exception = await Assert.ThrowsAsync<VideoProviderUnavailableException>(() => Provider(stub).GetStatusAsync(providerVideoId));
        Assert.Equal(VideoProviderFailure.InvalidVideoId, exception.Failure);
        Assert.Empty(stub.Requests);
    }

    // ---------------------------------------------------------------- staff preview (A8)

    [Fact]
    public async Task CreatePreview_AsksForAShortLivedSignedToken_AndBuildsTheCustomerPlayerAddress()
    {
        const string SignedToken = "eyJhbGciOiJSUzI1NiJ9.eyJzdWIiOiJlYTk1In0.c2lnbmF0dXJl";
        var stub = new StubHandler(_ => Status(HttpStatusCode.OK, $$$"""{"success":true,"result":{"token":"{{{SignedToken}}}"}}"""));

        var ticket = await Provider(stub).CreatePreviewAsync(MediaId, TimeSpan.FromMinutes(10));

        var request = Assert.Single(stub.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal($"https://api.cloudflare.com/client/v4/accounts/{Account}/stream/{MediaId}/token", request.Uri);
        Assert.Equal("Bearer " + ApiToken, request.Header("Authorization"));
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal(Now.AddMinutes(10).ToUnixTimeSeconds(), body.RootElement.GetProperty("exp").GetInt64());
        Assert.Single(body.RootElement.EnumerateObject()); // no download, no other option

        Assert.Equal(
            (CloudflareStreamVideoProvider.Name, $"https://customer-{CustomerCode}.cloudflarestream.com/{SignedToken}/iframe", Now.AddMinutes(10)),
            (ticket.Provider, ticket.Url, ticket.ExpiresAt));
    }

    [Theory]
    [InlineData("""{"success":true,"result":{"token":"../../evil"}}""")]
    [InlineData("""{"success":true,"result":{"token":""}}""")]
    [InlineData("""{"success":true,"result":{"token":42}}""")]
    [InlineData("""{"success":true,"result":{}}""")]
    [InlineData("""{"success":false,"result":{"token":"abc"}}""")]
    public async Task CreatePreview_AnUnexpectedToken_FailsClosed(string body) =>
        await Assert.ThrowsAsync<VideoProviderUnavailableException>(
            () => Provider(new StubHandler(_ => Status(HttpStatusCode.OK, body))).CreatePreviewAsync(MediaId, TimeSpan.FromMinutes(10)));

    // ---------------------------------------------------------------- helpers

    private static CloudflareStreamVideoProvider Provider(StubHandler stub) =>
        new(
            new CloudflareStreamOptions { AccountId = Account, CustomerCode = CustomerCode, ApiToken = ApiToken, UploadLifetimeSeconds = 3600 },
            new CloudflareStreamTransport(stub),
            new FixedTime(Now));

    private static void AssertNoSecret(Exception exception)
    {
        var text = exception.ToString();
        Assert.DoesNotContain(ApiToken, text, StringComparison.Ordinal);
        Assert.DoesNotContain(UploadAddress, text, StringComparison.Ordinal);
        Assert.Null(exception.InnerException);
    }

    /// <summary>Upload-Metadata: comma-separated <c>key base64</c> pairs or bare keys.</summary>
    private static Dictionary<string, string?> Metadata(string header) =>
        header.Split(',').Select(pair => pair.Split(' ')).ToDictionary(
            parts => parts[0],
            parts => parts.Length == 2 ? Encoding.UTF8.GetString(Convert.FromBase64String(parts[1])) : null,
            StringComparer.Ordinal);

    private static HttpResponseMessage Created(string? location, params string?[] mediaIds)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Created);
        response.Headers.TryAddWithoutValidation("Tus-Resumable", "1.0.0");
        if (location is not null)
        {
            response.Headers.TryAddWithoutValidation("Location", location);
        }

        foreach (var id in mediaIds.OfType<string>())
        {
            response.Headers.TryAddWithoutValidation("stream-media-id", id);
        }

        return response;
    }

    private static HttpResponseMessage Status(HttpStatusCode code, string body, bool retryAfter = false)
    {
        var response = new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (retryAfter)
        {
            response.Headers.TryAddWithoutValidation("Retry-After", "300");
        }

        return response;
    }

    private sealed record RecordedRequest(HttpMethod Method, string Uri, IReadOnlyDictionary<string, string> Headers, byte[] Body)
    {
        public string? Header(string name) => Headers.TryGetValue(name, out var value) ? value : null;
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<RecordedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var headers = request.Headers.Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>())
                .ToDictionary(header => header.Key, header => string.Join(",", header.Value), StringComparer.OrdinalIgnoreCase);
            var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            Requests.Add(new RecordedRequest(request.Method, request.RequestUri!.AbsoluteUri, headers, body));
            return answer(request);
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
