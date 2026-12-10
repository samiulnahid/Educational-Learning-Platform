using System.Net;
using Amazon.S3;
using LearningPlatform.Application.Common.Storage;
using Xunit.Sdk;

namespace LearningPlatform.IntegrationTests.Storage;

/// <summary>
/// Offline proof of the live smoke tests' own logic (<see cref="R2LiveChecks"/>), using <see cref="FakeR2"/>: the
/// store's real PUT passes the request check, and each forbidden shape (aws-chunked, chunked transfer, trailers,
/// checksum headers, a missing length, a wrong MD5) fails it; printed headers never include Authorization or a
/// credential; cleanup tries every key even after a failure, keeps the test's own failure, and names leftover keys.
/// </summary>
public sealed class R2LiveChecksTests : IDisposable
{
    private readonly string _temporary = Path.Combine(Path.GetTempPath(), "lp-r2-checks-" + Guid.NewGuid().ToString("N"));
    private readonly FakeR2 _r2 = new();
    private readonly List<string> _output = [];

    public void Dispose()
    {
        _r2.Dispose();
        if (Directory.Exists(_temporary))
        {
            Directory.Delete(_temporary, recursive: true);
        }
    }

    // ---------------------------------------------------------------- request check

    [Fact]
    public async Task AssertStorePut_AcceptsTheStoresRealPut_AndPrintsOnlySafeHeaders()
    {
        var bytes = new byte[] { 1, 2, 3, 4 };
        var put = await StorePutAsync(bytes);

        R2LiveChecks.AssertStorePut(put, bytes, _output.Add, "store PUT");

        var printed = Assert.Single(_output);
        Assert.Contains("If-None-Match=*", printed, StringComparison.Ordinal);
        Assert.Contains("Content-Length=4", printed, StringComparison.Ordinal);
        Assert.Contains("x-amz-content-sha256=UNSIGNED-PAYLOAD", printed, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Authorization", put.Headers.Keys); // recorded in memory ...
        foreach (var hidden in new[] { "Authorization", "AWS4-HMAC-SHA256", "Credential", "Signature", FakeR2.AccessKeyId, FakeR2.SecretAccessKey, "x-amz-date" })
        {
            Assert.DoesNotContain(hidden, printed, StringComparison.OrdinalIgnoreCase); // ... never printed
        }
    }

    public static TheoryData<string> ForbiddenShapes =>
    [
        "aws-chunked", "content-encoding", "chunked-transfer", "transfer-encoding", "trailer", "decoded-length",
        "checksum-crc32", "checksum-sha256", "sdk-checksum", "signed-payload", "no-length", "wrong-length", "no-condition",
        "wrong-md5", "no-md5",
    ];

    [Theory]
    [MemberData(nameof(ForbiddenShapes))]
    public async Task AssertStorePut_RefusesEveryForbiddenShape(string shape)
    {
        var bytes = new byte[] { 1, 2, 3, 4 };
        var put = await StorePutAsync(bytes);
        var headers = new Dictionary<string, string>(put.Headers, StringComparer.OrdinalIgnoreCase);
        var chunked = false;
        switch (shape)
        {
            case "aws-chunked": headers["Content-Encoding"] = "aws-chunked"; break;
            case "content-encoding": headers["Content-Encoding"] = "gzip"; break;
            case "chunked-transfer": chunked = true; break;
            case "transfer-encoding": headers["Transfer-Encoding"] = "chunked"; break;
            case "trailer": headers["x-amz-trailer"] = "x-amz-checksum-crc32"; break;
            case "decoded-length": headers["x-amz-decoded-content-length"] = "4"; break;
            case "checksum-crc32": headers["x-amz-checksum-crc32"] = "AAAAAA=="; break;
            case "checksum-sha256": headers["X-Amz-Checksum-Sha256"] = "AAAA"; break;
            case "sdk-checksum": headers["x-amz-sdk-checksum-algorithm"] = "CRC32"; break;
            case "signed-payload": headers["x-amz-content-sha256"] = "STREAMING-UNSIGNED-PAYLOAD-TRAILER"; break;
            case "no-length": headers.Remove("Content-Length"); break;
            case "wrong-length": headers["Content-Length"] = "5"; break;
            case "no-condition": headers.Remove("If-None-Match"); break;
            case "wrong-md5": headers["Content-MD5"] = "AAAAAAAAAAAAAAAAAAAAAA=="; break;
            case "no-md5": headers.Remove("Content-MD5"); break;
        }

        Assert.ThrowsAny<XunitException>(() =>
            R2LiveChecks.AssertStorePut(put with { Headers = headers, Chunked = chunked }, bytes, _output.Add, "mutated PUT"));
    }

    [Fact]
    public void Safe_PrintsChecksumHeadersAndTheirValues_ButNeverAuthorization()
    {
        var request = new FakeR2.Recorded("PUT", new Uri("https://example.invalid/b/k"), new Dictionary<string, string>
        {
            ["Authorization"] = $"AWS4-HMAC-SHA256 Credential={FakeR2.AccessKeyId}/x, Signature=abc",
            ["x-amz-security-token"] = "token-value",
            ["x-amz-checksum-crc32"] = "AAAAAA==",
            ["Content-Encoding"] = "aws-chunked",
        }, [], Chunked: true);

        var printed = R2LiveChecks.Safe(request);

        Assert.Contains("x-amz-checksum-crc32=AAAAAA==", printed, StringComparison.Ordinal);
        Assert.Contains("Content-Encoding=aws-chunked", printed, StringComparison.Ordinal);
        Assert.Contains("chunked=True", printed, StringComparison.Ordinal);
        foreach (var hidden in new[] { "Authorization", FakeR2.AccessKeyId, "Signature", "token-value", "x-amz-security-token" })
        {
            Assert.DoesNotContain(hidden, printed, StringComparison.OrdinalIgnoreCase);
        }
    }

    // ---------------------------------------------------------------- cleanup

    [Fact]
    public async Task Cleanup_TriesEveryKey_AfterADeleteFails_KeepsTheTestsOwnFailure_AndNamesTheKeys()
    {
        var keys = new[] { Key(), Key(), Key() };
        var deleted = new List<string>();

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => R2LiveChecks.RunThenCleanUpAsync(
            () => throw new InvalidOperationException("the test's own failure"),
            keys,
            key =>
            {
                deleted.Add(key);
                return key == keys[0] ? throw new AmazonS3Exception("network", Amazon.Runtime.ErrorType.Unknown, "InternalError", "id", HttpStatusCode.InternalServerError) : Task.CompletedTask;
            },
            key => Task.FromResult(key == keys[0]),
            () => false,
            _output.Add));

        Assert.Equal("the test's own failure", thrown.Message);
        Assert.Equal(keys, deleted); // the later keys were still deleted
        var report = string.Join("\n", _output);
        Assert.Contains($"delete {keys[0]}: AmazonS3Exception 500 InternalError", report, StringComparison.Ordinal);
        Assert.Contains($"still present after delete: {keys[0]}", report, StringComparison.Ordinal);
        Assert.Contains(string.Join(", ", keys), report, StringComparison.Ordinal);
        Assert.DoesNotContain("network", report, StringComparison.Ordinal); // service messages are not printed
    }

    [Fact]
    public async Task Cleanup_AfterAPassingTest_FailsOnAnyProblem_IncludingAnUnconfirmedDelete_OrTemporaryFiles()
    {
        var keys = new[] { Key(), Key() };

        await Assert.ThrowsAnyAsync<XunitException>(() => R2LiveChecks.RunThenCleanUpAsync(
            () => Task.CompletedTask, keys, _ => Task.CompletedTask, _ => throw new HttpRequestException("down"), () => false, _output.Add));
        Assert.Contains(_output, line => line.Contains($"could not confirm {keys[1]} is gone: HttpRequestException", StringComparison.Ordinal));

        await Assert.ThrowsAnyAsync<XunitException>(() => R2LiveChecks.RunThenCleanUpAsync(
            () => Task.CompletedTask, keys, _ => Task.CompletedTask, _ => Task.FromResult(false), () => true, _output.Add));
    }

    [Fact]
    public async Task Cleanup_DeletesOnlyTheGeneratedKeys_AndPassesWhenAllAreGone()
    {
        var keys = new[] { Key(), Key() };
        _r2.Objects["content-assets/ffffffffffffffffffffffffffffffff"] = [7]; // an unrelated object
        foreach (var key in keys)
        {
            _r2.Objects[key] = [1];
        }

        using var store = _r2.Store(_temporary, new R2FileStoreTests.CapturingLogger());
        await R2LiveChecks.RunThenCleanUpAsync(
            () => Task.CompletedTask,
            keys,
            key => store.DeleteAsync(key),
            async key =>
            {
                await using var left = await store.OpenReadAsync(key);
                return left is not null;
            },
            () => false,
            _output.Add);

        Assert.Equal(["content-assets/ffffffffffffffffffffffffffffffff"], _r2.Objects.Keys);
        Assert.All(_r2.Requests, request => Assert.Contains(FakeR2.KeyOf(request.Uri.AbsolutePath), keys)); // only those keys; never a listing
        Assert.Equal("Cleanup: 2 generated key(s) deleted and confirmed gone.", Assert.Single(_output));
    }

    // ---------------------------------------------------------------- helpers

    private static string Key() => StorageKeys.ContentAsset(Guid.NewGuid());

    /// <summary>The PUT the real store sends for <paramref name="bytes"/>, as the fake recorded it.</summary>
    private async Task<FakeR2.Recorded> StorePutAsync(byte[] bytes)
    {
        using var store = _r2.Store(_temporary, new R2FileStoreTests.CapturingLogger());
        await store.WriteAsync(Key(), new MemoryStream(bytes));
        return _r2.Requests.Last(request => request.Method == "PUT");
    }
}
