using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using LearningPlatform.Application.Common.Storage;
using LearningPlatform.Infrastructure.Storage;
using Xunit.Abstractions;

namespace LearningPlatform.IntegrationTests.Storage;

/// <summary>
/// Runs only when <c>LP_R2_LIVE=1</c> and the four <c>LP_R2_TEST_*</c> variables are set (Run-R2LiveSmoke.ps1 does
/// both after its own checks); otherwise skipped. The bucket must be a dedicated TEST bucket.
/// </summary>
public sealed class R2LiveFactAttribute : FactAttribute
{
    public R2LiveFactAttribute()
    {
        if (R2LiveTarget.Problem() is { } problem)
        {
            Skip = problem;
        }
    }
}

/// <summary>The live test target, read from the environment and checked; the credentials are never printed.</summary>
internal static partial class R2LiveTarget
{
    public static string? Problem()
    {
        if (Environment.GetEnvironmentVariable("LP_R2_LIVE") != "1")
        {
            return "Live R2 smoke test: run Storage/Run-R2LiveSmoke.ps1 (LP_R2_LIVE is not set).";
        }

        foreach (var name in new[] { "LP_R2_TEST_ACCOUNT_ID", "LP_R2_TEST_BUCKET", "LP_R2_TEST_ACCESS_KEY_ID", "LP_R2_TEST_SECRET_ACCESS_KEY" })
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(name)))
            {
                return $"Live R2 smoke test: {name} is not set.";
            }
        }

        if (!AccountPattern().IsMatch(Environment.GetEnvironmentVariable("LP_R2_TEST_ACCOUNT_ID")!))
        {
            return "Live R2 smoke test: LP_R2_TEST_ACCOUNT_ID is not a Cloudflare account id.";
        }

        return IsTestBucket(Environment.GetEnvironmentVariable("LP_R2_TEST_BUCKET")!)
            ? null
            : "Live R2 smoke test: LP_R2_TEST_BUCKET must be a dedicated test bucket (a '-test' or 'test-' name part, no 'prod').";
    }

    /// <summary>A valid bucket name with a separate <c>test</c> part and nothing that looks like production.</summary>
    public static bool IsTestBucket(string bucket) =>
        BucketPattern().IsMatch(bucket) && TestPart().IsMatch(bucket) && !bucket.Contains("prod", StringComparison.Ordinal) && !bucket.Contains("live", StringComparison.Ordinal);

    public static R2FileStorageOptions Options() => new()
    {
        AccountId = Environment.GetEnvironmentVariable("LP_R2_TEST_ACCOUNT_ID"),
        Bucket = Environment.GetEnvironmentVariable("LP_R2_TEST_BUCKET"),
        AccessKeyId = Environment.GetEnvironmentVariable("LP_R2_TEST_ACCESS_KEY_ID"),
        SecretAccessKey = Environment.GetEnvironmentVariable("LP_R2_TEST_SECRET_ACCESS_KEY"),
    };

    [GeneratedRegex("^[0-9a-f]{32}$")]
    private static partial Regex AccountPattern();

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$")]
    private static partial Regex BucketPattern();

    [GeneratedRegex("(^|-)test(-|$)")]
    private static partial Regex TestPart();
}

/// <summary>
/// OB-61 part 4 LIVE checks against a dedicated, non-production R2 bucket. Each test deletes every object key it
/// generated (only those: nothing is listed), keeps its own failure, and reports cleanup problems with the exact keys.
/// Output names HTTP statuses, S3 error codes and safe request headers only, never Authorization or a credential.
/// Run with Storage/Run-R2LiveSmoke.ps1.
/// </summary>
[Trait("Category", "R2Live")]
public sealed class R2LiveSmokeTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _temporary = Path.Combine(Path.GetTempPath(), "lp-r2-live-" + Guid.NewGuid().ToString("N"));
    private readonly Recorder _recorder = new();
    private readonly List<string> _written = [];

    public void Dispose()
    {
        _recorder.Dispose();
        if (Directory.Exists(_temporary))
        {
            Directory.Delete(_temporary, recursive: true);
        }
    }

    [R2LiveFact]
    public async Task L1_WriteReadDelete_TheOutgoingPutIsUnchunkedConditionalAndChecksumFree_AndReadAfterWriteIsImmediate()
    {
        await WithStoreAsync(async (store, raw) =>
        {
            var bytes = RandomNumberGenerator.GetBytes(1_500_000);
            var key = Track(StorageKeys.ContentAsset(Guid.NewGuid()));

            await store.WriteAsync(key, new MemoryStream(bytes));
            R2LiveChecks.AssertStorePut(LastPut(), bytes, output.WriteLine, "L1 store PUT");

            Assert.Equal(SHA256.HashData(bytes), SHA256.HashData(await ReadAllAsync(store, key)));
            await store.DeleteAsync(key);
            Assert.Null(await store.OpenReadAsync(key));
            await store.DeleteAsync(key); // a missing object is not an error
            output.WriteLine("L1 passed: R2 accepted the unchunked conditional PUT with Content-MD5; read-after-write immediate; delete idempotent.");
        });
    }

    [R2LiveFact]
    public async Task L2_IfNoneMatch_RefusesAnExistingKey_AndTheObjectIsUnchanged()
    {
        await WithStoreAsync(async (store, raw) =>
        {
            var key = Track(StorageKeys.ContentAsset(Guid.NewGuid()));
            await store.WriteAsync(key, new MemoryStream([1, 2, 3]));

            await Assert.ThrowsAsync<FileStoreUnavailableException>(() => store.WriteAsync(key, new MemoryStream([9, 9, 9, 9])));

            Assert.Equal([1, 2, 3], await ReadAllAsync(store, key));
            Assert.Contains(_recorder.Statuses, status => status == 412);
            output.WriteLine("L2 passed: an existing key answered 412 and was not overwritten.");
        });
    }

    [R2LiveFact]
    public async Task L3_AWrongContentMd5_WasSent_IsRefusedWithADigestError_AndLeavesNoObject()
    {
        await WithStoreAsync(async (store, raw) =>
        {
            var key = Track(StorageKeys.ContentAsset(Guid.NewGuid()));
            var wrongMd5 = Convert.ToBase64String(MD5.HashData(new byte[] { 9 }));
            var request = UnsignedPut(key, [1, 2, 3, 4]);
            request.Headers.ContentMD5 = wrongMd5;

            var refused = await Assert.ThrowsAsync<AmazonS3Exception>(() => raw.PutObjectAsync(request));

            var sent = LastPut();
            output.WriteLine($"L3: a wrong Content-MD5 answered {(int)refused.StatusCode} {refused.ErrorCode}. Sent: {R2LiveChecks.Safe(sent)}");
            Assert.Equal(wrongMd5, sent.Headers["Content-MD5"]);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains(refused.ErrorCode, new[] { "BadDigest", "InvalidDigest" });
            Assert.Null(await store.OpenReadAsync(key));
        });
    }

    /// <summary>
    /// Observes the configuration of Cloudflare's .NET guide: the client's checksum settings left at the SDK defaults
    /// (RequestChecksumCalculation and ResponseChecksumValidation WHEN_SUPPORTED) and chunk encoding at its default,
    /// with the guide's per-request flags DisablePayloadSigning = true and DisableDefaultChecksumValidation = true. This
    /// is NOT the pure SDK default (those flags change it). The outcome is recorded, not asserted. The store's own PUT
    /// (checksums WHEN_REQUIRED, chunk encoding off) is then asserted.
    /// </summary>
    [R2LiveFact]
    public async Task L4_CloudflareGuideFlags_WithDefaultClientChecksumSettings_AreObserved_AndTheStorePutCarriesNoChecksum()
    {
        await WithStoreAsync(async (store, raw) =>
        {
            var options = R2LiveTarget.Options();
            var guideConfig = new AmazonS3Config
            {
                ServiceURL = options.Endpoint,
                AuthenticationRegion = "auto",
                ForcePathStyle = true,
                IgnoreConfiguredEndpointUrls = true,
                HttpClientFactory = _recorder.Factory,
                MaxErrorRetry = 0,
            };
            output.WriteLine($"L4: guide client settings: RequestChecksumCalculation={guideConfig.RequestChecksumCalculation}, ResponseChecksumValidation={guideConfig.ResponseChecksumValidation}; " +
                "request flags: DisablePayloadSigning=true, DisableDefaultChecksumValidation=true, UseChunkEncoding=default.");
            using var guideClient = new AmazonS3Client(new BasicAWSCredentials(options.AccessKeyId, options.SecretAccessKey), guideConfig);
            var key = Track(StorageKeys.ContentAsset(Guid.NewGuid()));
            var putsBefore = PutCount();
            var request = new PutObjectRequest
            {
                BucketName = options.Bucket,
                Key = key,
                InputStream = new MemoryStream([1, 2, 3, 4, 5]),
                DisablePayloadSigning = true,
                DisableDefaultChecksumValidation = true,
            };
            try
            {
                await guideClient.PutObjectAsync(request);
                output.WriteLine("L4: R2 ACCEPTED the guide-configured PUT.");
            }
            catch (AmazonServiceException exception)
            {
                output.WriteLine($"L4: R2 REFUSED the guide-configured PUT: {(int)exception.StatusCode} {exception.ErrorCode}.");
            }
            catch (AmazonClientException exception)
            {
                output.WriteLine($"L4: the SDK failed before or while sending the guide-configured PUT: {exception.GetType().Name}.");
            }

            output.WriteLine(PutCount() > putsBefore
                ? $"L4: guide-configured PUT as sent: {R2LiveChecks.Safe(LastPut())}"
                : "L4: the guide-configured PUT was never sent.");

            var bytes = new byte[] { 1, 2, 3 };
            await store.WriteAsync(Track(StorageKeys.ContentAsset(Guid.NewGuid())), new MemoryStream(bytes));
            R2LiveChecks.AssertStorePut(LastPut(), bytes, output.WriteLine, "L4 store PUT");
        });
    }

    [R2LiveFact]
    public async Task L5_TheLargestAcceptedFile_IsOnePut_AndRoundTrips()
    {
        await WithStoreAsync(async (store, raw) =>
        {
            var bytes = RandomNumberGenerator.GetBytes(25 * 1024 * 1024);
            var key = Track(StorageKeys.ContentAsset(Guid.NewGuid()));
            var putsBefore = PutCount();

            await store.WriteAsync(key, new MemoryStream(bytes));

            Assert.Equal(1, PutCount() - putsBefore);
            R2LiveChecks.AssertStorePut(LastPut(), bytes, output.WriteLine, "L5 store PUT");
            Assert.Equal(SHA256.HashData(bytes), SHA256.HashData(await ReadAllAsync(store, key)));
            output.WriteLine("L5 passed: a 25 MiB object was written in exactly one PUT and read back with the same SHA-256.");
        });
    }

    /// <summary>Only that the R2 S3 API endpoint refuses an unsigned request. It says nothing about the bucket's public
    /// access (r2.dev URL, custom domains): check those in the Cloudflare dashboard.</summary>
    [R2LiveFact]
    public async Task L6_TheR2ApiEndpoint_RejectsAnUnsignedRequest()
    {
        await WithStoreAsync(async (store, raw) =>
        {
            var key = Track(StorageKeys.ContentAsset(Guid.NewGuid()));
            await store.WriteAsync(key, new MemoryStream([1, 2, 3]));
            var options = R2LiveTarget.Options();

            using var unsigned = new HttpClient();
            using var response = await unsigned.GetAsync(new Uri($"{options.Endpoint}/{options.Bucket}/{key}"));

            output.WriteLine($"L6: an unsigned GET to the R2 API endpoint answered {(int)response.StatusCode}. (Not evidence of bucket privacy.)");
            Assert.Contains((int)response.StatusCode, new[] { 400, 401, 403 });
        });
    }

    private FakeR2.Recorded LastPut() => _recorder.Requests.Last(request => request.Method == "PUT");

    private int PutCount() => _recorder.Requests.Count(request => request.Method == "PUT");

    // ---------------------------------------------------------------- helpers

    private string Track(string key)
    {
        _written.Add(key);
        return key;
    }

    /// <summary>Runs <paramref name="test"/> with the store and a raw client (both through the recorder), then cleans up
    /// every generated key (<see cref="R2LiveChecks.RunThenCleanUpAsync"/>).</summary>
    private async Task WithStoreAsync(Func<R2FileStore, AmazonS3Client, Task> test)
    {
        var options = R2LiveTarget.Options();
        Assert.Null(R2LiveTarget.Problem());
        Assert.True(R2LiveTarget.IsTestBucket(options.Bucket!));
        Assert.True(options.IsValid(), "The LP_R2_TEST_* values are not valid R2 settings.");

        using var raw = R2FileStore.CreateClient(options, _recorder.Factory);
        using var store = new R2FileStore(R2FileStore.CreateClient(options, _recorder.Factory), options.Bucket!, _temporary, new R2FileStoreTests.CapturingLogger());
        Assert.Equal($"https://{options.AccountId}.r2.cloudflarestorage.com", raw.Config.ServiceURL.TrimEnd('/'));

        await R2LiveChecks.RunThenCleanUpAsync(
            () => test(store, raw),
            _written,
            key => raw.DeleteObjectAsync(new DeleteObjectRequest { BucketName = options.Bucket, Key = key }),
            async key =>
            {
                await using var left = await store.OpenReadAsync(key);
                return left is not null;
            },
            () => Directory.Exists(_temporary) && Directory.GetFiles(_temporary).Length > 0,
            output.WriteLine);
    }

    private static PutObjectRequest UnsignedPut(string key, byte[] bytes)
    {
        var request = new PutObjectRequest
        {
            BucketName = R2LiveTarget.Options().Bucket,
            Key = key,
            InputStream = new MemoryStream(bytes),
            IfNoneMatch = "*",
            UseChunkEncoding = false,
            DisablePayloadSigning = true,
            DisableDefaultChecksumValidation = true,
        };
        request.Headers.ContentLength = bytes.Length;
        return request;
    }

    private static async Task<byte[]> ReadAllAsync(IFileStore store, string key)
    {
        await using var stream = await store.OpenReadAsync(key);
        Assert.NotNull(stream);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        return copy.ToArray();
    }

    /// <summary>
    /// Records each outgoing request exactly as the SDK hands it to the HTTP handler (headers and whether chunked
    /// transfer is requested; Content-Length is taken from the content, as the handler will send it) and each response
    /// status. Header values stay in memory; only <see cref="R2LiveChecks.Safe"/> ones are ever printed.
    /// </summary>
    private sealed class Recorder : DelegatingHandler
    {
        public Recorder()
            : base(new HttpClientHandler())
        {
            Factory = new RecordingFactory(this);
        }

        public HttpClientFactory Factory { get; }

        public ConcurrentQueue<FakeR2.Recorded> Requests { get; } = new();

        public ConcurrentQueue<int> Statuses { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var headers = request.Headers.Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>())
                .ToDictionary(header => header.Key, header => string.Join(",", header.Value), StringComparer.OrdinalIgnoreCase);
            if (request.Content?.Headers.ContentLength is { } length)
            {
                headers["Content-Length"] = length.ToString(CultureInfo.InvariantCulture);
            }
            else
            {
                headers.Remove("Content-Length");
            }

            Requests.Enqueue(new FakeR2.Recorded(request.Method.Method, request.RequestUri!, headers, [], request.Headers.TransferEncodingChunked == true));
            var response = await base.SendAsync(request, cancellationToken);
            Statuses.Enqueue((int)response.StatusCode);
            return response;
        }

        private sealed class RecordingFactory(Recorder recorder) : HttpClientFactory
        {
            public override HttpClient CreateHttpClient(IClientConfig clientConfig) => new(recorder, disposeHandler: false);

            public override bool UseSDKHttpClientCaching(IClientConfig clientConfig) => false;

            public override bool DisposeHttpClientsAfterUse(IClientConfig clientConfig) => false;
        }
    }
}

/// <summary>
/// The request checks and the cleanup of the live smoke tests, separate so they are also tested offline
/// (<see cref="R2LiveChecksTests"/>).
/// </summary>
internal static class R2LiveChecks
{
    /// <summary>The request headers that may be printed: no Authorization, no token, no credential material.</summary>
    private static readonly string[] SafeHeaders =
    [
        "Content-Length", "Content-Type", "Content-Encoding", "Transfer-Encoding", "Content-MD5", "If-None-Match",
        "x-amz-content-sha256", "x-amz-trailer", "x-amz-decoded-content-length", "x-amz-sdk-checksum-algorithm",
    ];

    /// <summary>
    /// The store's PUT exactly as it left the client: a known Content-Length (so the handler cannot fall back to
    /// chunked transfer), no Content-Encoding (so no aws-chunked), no Transfer-Encoding, the conditional header, a
    /// Content-MD5 of these bytes, an unsigned payload, and no trailer, decoded length or checksum header of any kind.
    /// </summary>
    public static void AssertStorePut(FakeR2.Recorded put, byte[] bytes, Action<string> write, string label)
    {
        write($"{label} as sent: {Safe(put)}");
        Assert.Equal("PUT", put.Method);
        Assert.Equal(bytes.Length.ToString(CultureInfo.InvariantCulture), put.Headers.GetValueOrDefault("Content-Length"));
        Assert.False(put.Headers.ContainsKey("Content-Encoding"), "Content-Encoding (aws-chunked) must not be sent.");
        Assert.False(put.Chunked, "Chunked transfer encoding must not be used.");
        Assert.False(put.Headers.ContainsKey("Transfer-Encoding"), "Transfer-Encoding must not be sent.");
        Assert.Equal("*", put.Headers.GetValueOrDefault("If-None-Match"));
        Assert.Equal(Convert.ToBase64String(MD5.HashData(bytes)), put.Headers.GetValueOrDefault("Content-MD5"));
        Assert.Equal("UNSIGNED-PAYLOAD", put.Headers.GetValueOrDefault("x-amz-content-sha256"));
        Assert.False(put.Headers.ContainsKey("x-amz-trailer"), "x-amz-trailer must not be sent.");
        Assert.False(put.Headers.ContainsKey("x-amz-decoded-content-length"), "x-amz-decoded-content-length must not be sent.");
        Assert.False(put.Headers.ContainsKey("x-amz-sdk-checksum-algorithm"), "x-amz-sdk-checksum-algorithm must not be sent.");
        Assert.DoesNotContain(put.Headers.Keys, name => name.StartsWith("x-amz-checksum", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The safe headers of a request (names and values) plus any checksum header; never Authorization.</summary>
    public static string Safe(FakeR2.Recorded request)
    {
        var shown = request.Headers
            .Where(header => SafeHeaders.Contains(header.Key, StringComparer.OrdinalIgnoreCase)
                || header.Key.StartsWith("x-amz-checksum", StringComparison.OrdinalIgnoreCase))
            .OrderBy(header => header.Key, StringComparer.OrdinalIgnoreCase)
            .Select(header => $"{header.Key}={header.Value}");
        return $"{request.Method}; chunked={request.Chunked}; " + string.Join("; ", shown);
    }

    /// <summary>
    /// Runs <paramref name="test"/>, then deletes each generated key independently (an earlier failure never skips a
    /// later key) and checks each is gone; nothing is listed. The test's own failure is rethrown unchanged. Cleanup
    /// problems are printed with the exact keys and, when the test itself passed, fail it.
    /// </summary>
    public static async Task RunThenCleanUpAsync(
        Func<Task> test,
        IReadOnlyList<string> keys,
        Func<string, Task> delete,
        Func<string, Task<bool>> stillPresent,
        Func<bool> temporaryFilesLeft,
        Action<string> write)
    {
        ExceptionDispatchInfo? failure = null;
        try
        {
            await test();
        }
        catch (Exception exception)
        {
            failure = ExceptionDispatchInfo.Capture(exception);
        }

        var problems = new List<string>();
        foreach (var key in keys)
        {
            try
            {
                await delete(key);
            }
            catch (Exception exception)
            {
                problems.Add($"delete {key}: {Describe(exception)}");
            }
        }

        foreach (var key in keys)
        {
            try
            {
                if (await stillPresent(key))
                {
                    problems.Add($"still present after delete: {key}");
                }
            }
            catch (Exception exception)
            {
                problems.Add($"could not confirm {key} is gone: {Describe(exception)}");
            }
        }

        if (temporaryFilesLeft())
        {
            problems.Add("temporary upload files were left behind");
        }

        if (problems.Count > 0)
        {
            write($"CLEANUP PROBLEMS ({problems.Count}); keys generated by this test: {string.Join(", ", keys)}");
            foreach (var problem in problems)
            {
                write("  " + problem);
            }
        }
        else
        {
            write($"Cleanup: {keys.Count} generated key(s) deleted and confirmed gone.");
        }

        failure?.Throw();
        Assert.True(problems.Count == 0, "Cleanup failed; see the keys in the test output.");
    }

    /// <summary>The exception type and, for a service error, its status and code (never its message).</summary>
    private static string Describe(Exception exception) =>
        exception is AmazonServiceException service
            ? $"{exception.GetType().Name} {(int)service.StatusCode} {service.ErrorCode}"
            : exception.GetType().Name;
}
