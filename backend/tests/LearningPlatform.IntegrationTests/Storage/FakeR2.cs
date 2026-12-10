using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Amazon.Runtime;
using LearningPlatform.Infrastructure.Storage;
using Microsoft.Extensions.Logging;

namespace LearningPlatform.IntegrationTests.Storage;

/// <summary>
/// TEST-ONLY: an in-memory S3/R2 endpoint behind the SDK's HTTP client (no network). It records every request
/// (method, path, headers, body) and keeps objects per key with R2's documented behaviour: <c>If-None-Match: *</c>
/// refuses an existing key (412), a wrong <c>Content-MD5</c> is refused (400 BadDigest), a missing key is 404
/// NoSuchKey, DELETE is idempotent (204). <see cref="Override"/> can answer any request instead (faults).
/// </summary>
public sealed class FakeR2 : HttpMessageHandler
{
    public const string AccountId = "0123456789abcdef0123456789abcdef";
    public const string Bucket = "lp-unit-test";
    public const string AccessKeyId = "TESTACCESSKEYID0000000000";
    public const string SecretAccessKey = "test-secret-access-key-never-logged-0000000000";

    public ConcurrentDictionary<string, byte[]> Objects { get; } = new(StringComparer.Ordinal);

    public ConcurrentQueue<Recorded> Requests { get; } = new();

    /// <summary>Answers a request instead of the bucket when it returns a response (or throws, as a network failure).</summary>
    public Func<HttpRequestMessage, HttpResponseMessage?>? Override { get; set; }

    /// <summary>
    /// Sees each request the bucket handled and its answer, after the bucket's state changed: it may return the answer,
    /// replace it, or throw (a response lost after a commit).
    /// </summary>
    public Func<Recorded, HttpResponseMessage, HttpResponseMessage>? AfterHandled { get; set; }

    /// <summary>
    /// Awaited before a request is answered, with the request's own token: it may delay the answer (headers that never
    /// arrive) or throw.
    /// </summary>
    public Func<Recorded, CancellationToken, Task>? BeforeAnswer { get; set; }

    /// <summary>The body of the next successful GET is served by this stream (to observe streaming and disposal).</summary>
    public Func<byte[], Stream>? ResponseBody { get; set; }

    public static R2FileStorageOptions Options() => new()
    {
        AccountId = AccountId,
        Bucket = Bucket,
        AccessKeyId = AccessKeyId,
        SecretAccessKey = SecretAccessKey,
    };

    /// <summary>A store over this fake, spooling to <paramref name="temporaryDirectory"/>.</summary>
    internal R2FileStore Store(string temporaryDirectory, ILogger<R2FileStore> logger, TimeSpan? verificationTimeout = null, TimeSpan? writeTimeout = null) =>
        new(R2FileStore.CreateClient(Options(), new Factory(this)), Bucket, temporaryDirectory, logger, verificationTimeout, writeTimeout);

    public static string KeyOf(string path) => Uri.UnescapeDataString(path.TrimStart('/')[(Bucket.Length + 1)..]);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        var headers = request.Headers.Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>())
            .ToDictionary(header => header.Key, header => string.Join(",", header.Value), StringComparer.OrdinalIgnoreCase);
        var recorded = new Recorded(request.Method.Method, request.RequestUri!, headers, body, request.Headers.TransferEncodingChunked == true);
        Requests.Enqueue(recorded);
        if (BeforeAnswer is { } before)
        {
            await before(recorded, cancellationToken);
        }

        if (Override?.Invoke(request) is { } overridden)
        {
            return overridden;
        }

        var answer = Handle(request, headers, body);
        return AfterHandled is { } after ? after(recorded, answer) : answer;
    }

    private HttpResponseMessage Handle(HttpRequestMessage request, Dictionary<string, string> headers, byte[] body)
    {
        if (request.RequestUri!.Host != $"{AccountId}.r2.cloudflarestorage.com" || !request.RequestUri.AbsolutePath.StartsWith($"/{Bucket}/", StringComparison.Ordinal))
        {
            return Error(HttpStatusCode.BadRequest, "InvalidRequest");
        }

        var key = KeyOf(request.RequestUri.AbsolutePath);
        switch (request.Method.Method)
        {
            case "PUT":
                if (headers.TryGetValue("Content-MD5", out var md5) && md5 != Convert.ToBase64String(MD5.HashData(body)))
                {
                    return Error(HttpStatusCode.BadRequest, "BadDigest");
                }

                if (headers.TryGetValue("If-None-Match", out var condition) && condition == "*" && Objects.ContainsKey(key))
                {
                    return Error(HttpStatusCode.PreconditionFailed, "PreconditionFailed");
                }

                Objects[key] = body;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([]), Headers = { ETag = new EntityTagHeaderValue($"\"{Convert.ToHexStringLower(MD5.HashData(body))}\"") } };
            case "GET":
                if (!Objects.TryGetValue(key, out var stored))
                {
                    return Error(HttpStatusCode.NotFound, "NoSuchKey");
                }

                var content = new StreamContent(ResponseBody?.Invoke(stored) ?? new MemoryStream(stored));
                content.Headers.ContentLength = stored.Length;
                content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            case "DELETE":
                Objects.TryRemove(key, out _);
                return new HttpResponseMessage(HttpStatusCode.NoContent) { Content = new ByteArrayContent([]) };
            default:
                return Error(HttpStatusCode.MethodNotAllowed, "MethodNotAllowed");
        }
    }

    public static HttpResponseMessage Error(HttpStatusCode status, string code) => new(status)
    {
        Content = new StringContent(
            $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><Error><Code>{code}</Code><Message>{code}</Message></Error>",
            Encoding.UTF8,
            "application/xml"),
    };

    public sealed record Recorded(string Method, Uri Uri, IReadOnlyDictionary<string, string> Headers, byte[] Body, bool Chunked);

    /// <summary>Hands the SDK an <see cref="HttpClient"/> over the fake (never cached, so each store gets its own).</summary>
    private sealed class Factory(FakeR2 handler) : HttpClientFactory
    {
        public override HttpClient CreateHttpClient(IClientConfig clientConfig) => new(handler, disposeHandler: false);

        public override bool UseSDKHttpClientCaching(IClientConfig clientConfig) => false;

        public override bool DisposeHttpClientsAfterUse(IClientConfig clientConfig) => false;
    }
}
