using System.Net;
using System.Security.Cryptography;
using System.Text;
using Amazon.Runtime;
using Amazon.S3;
using LearningPlatform.Application.Common.Storage;
using LearningPlatform.Application.Content.Assets;
using LearningPlatform.Application.Content.Assets.Objects;
using LearningPlatform.Domain.Content;
using LearningPlatform.Infrastructure.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LearningPlatform.IntegrationTests.Storage;

/// <summary>
/// OB-61 part 4: the R2 store against <see cref="FakeR2"/> (no network, no credentials). Every write is ONE unchunked,
/// unsigned-payload PUT with the exact length, a matching Content-MD5 and <c>If-None-Match: *</c>, and none of the SDK
/// checksum headers R2 refuses; an existing object is never overwritten; refused, failed and cancelled writes send
/// nothing or leave nothing (no temporary file); reads stream; failures become <see cref="FileStoreUnavailableException"/>
/// and the logs name neither the endpoint, the bucket nor any credential. These prove the request shape only:
/// compatibility with real R2 is proven by the live smoke tests (<see cref="R2LiveSmokeTests"/>).
/// </summary>
public sealed class R2FileStoreTests : IDisposable
{
    private readonly string _temporary = Path.Combine(Path.GetTempPath(), "lp-r2-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeR2 _r2 = new();
    private readonly CapturingLogger _logger = new();
    private readonly R2FileStore _store;

    public R2FileStoreTests() => _store = _r2.Store(_temporary, _logger);

    public void Dispose()
    {
        _store.Dispose();
        _r2.Dispose();
        if (Directory.Exists(_temporary))
        {
            Directory.Delete(_temporary, recursive: true);
        }
    }

    // ---------------------------------------------------------------- writes

    [Fact]
    public async Task Write_IsOneUnchunkedUnsignedConditionalPut_WithExactLengthAndMd5_AndNoChecksumHeaders()
    {
        var key = NewKey();
        var bytes = RandomNumberGenerator.GetBytes(300_000);

        await _store.WriteAsync(key, new NonSeekableStream(bytes));

        var put = Assert.Single(_r2.Requests);
        Assert.Equal("PUT", put.Method);
        Assert.Equal($"https://{FakeR2.AccountId}.r2.cloudflarestorage.com/{FakeR2.Bucket}/{key}", put.Uri.GetLeftPart(UriPartial.Path));
        Assert.Equal(bytes, put.Body);
        Assert.False(put.Chunked);
        Assert.Equal(bytes.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), put.Headers["Content-Length"]);
        Assert.Equal(Convert.ToBase64String(MD5.HashData(bytes)), put.Headers["Content-MD5"]);
        Assert.Equal("*", put.Headers["If-None-Match"]);
        Assert.Equal("UNSIGNED-PAYLOAD", put.Headers["x-amz-content-sha256"]);
        Assert.StartsWith($"AWS4-HMAC-SHA256 Credential={FakeR2.AccessKeyId}/", put.Headers["Authorization"], StringComparison.Ordinal);
        Assert.Contains("/auto/s3/aws4_request", put.Headers["Authorization"], StringComparison.Ordinal);
        Assert.DoesNotContain(put.Headers.Keys, name =>
            name.StartsWith("x-amz-checksum", StringComparison.OrdinalIgnoreCase)
            || name.Equals("x-amz-sdk-checksum-algorithm", StringComparison.OrdinalIgnoreCase)
            || name.Equals("x-amz-trailer", StringComparison.OrdinalIgnoreCase)
            || name.Equals("x-amz-decoded-content-length", StringComparison.OrdinalIgnoreCase));
        Assert.False(put.Headers.TryGetValue("Content-Encoding", out var encoding) && encoding.Contains("aws-chunked", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(bytes, _r2.Objects[key]);
        AssertNoTemporaryFile();
    }

    [Fact]
    public async Task Write_AnExistingKey_IsRefusedWith412_AndTheObjectIsUnchanged()
    {
        var key = NewKey();
        await _store.WriteAsync(key, new MemoryStream([1, 2, 3]));

        await Assert.ThrowsAsync<FileStoreConflictException>(() => _store.WriteAsync(key, new MemoryStream([9, 9, 9])));

        Assert.Equal([1, 2, 3], _r2.Objects[key]);
        Assert.Equal(["PUT", "PUT", "GET"], _r2.Requests.Select(request => request.Method)); // refused, not retried; then verified
        Assert.Contains(_logger.Messages, message => message.Contains("already exists", StringComparison.Ordinal));
        Assert.Contains(_logger.Messages, message => message.Contains("different content", StringComparison.Ordinal));
        AssertNoTemporaryFile();
    }

    [Fact]
    public async Task Write_ARejectedUpload_SendsNothing_LeavesNoTemporaryFile_AndTheRejectionPropagates()
    {
        var oversized = new byte[ContentAssetFiles.MaxSizeBytes + 10];
        "%PDF-"u8.CopyTo(oversized);

        var rejected = await Assert.ThrowsAsync<ContentUploadRejectedException>(() =>
            _store.WriteAsync(NewKey(), new ContentUploadStream(new MemoryStream(oversized), ContentAssetKind.Pdf)));

        Assert.Equal(ContentUploadRejection.TooLarge, rejected.Reason);
        Assert.Empty(_r2.Requests);
        AssertNoTemporaryFile();
    }

    [Fact]
    public async Task Write_AClientReadFailure_PropagatesUnchanged_AndSendsNothing()
    {
        await Assert.ThrowsAsync<IOException>(() => _store.WriteAsync(NewKey(), new FailingStream()));

        Assert.Empty(_r2.Requests);
        AssertNoTemporaryFile();
    }

    [Fact]
    public async Task Write_Cancelled_SendsNothing_AndLeavesNoTemporaryFile()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.WriteAsync(NewKey(), new MemoryStream(new byte[1000]), cancellation.Token));

        Assert.Empty(_r2.Requests);
        AssertNoTemporaryFile();
    }

    [Fact]
    public async Task Write_LargerThanTheStoreLimit_SendsNothing()
    {
        await Assert.ThrowsAsync<FileStoreUnavailableException>(() =>
            _store.WriteAsync(NewKey(), new MemoryStream(new byte[R2FileStore.MaxObjectBytes + 1])));

        Assert.Empty(_r2.Requests);
        AssertNoTemporaryFile();
    }

    public static TheoryData<string> Faults => ["403", "500", "503", "network"];

    [Theory]
    [MemberData(nameof(Faults))]
    public async Task EveryOperation_AStorageFailure_IsUnavailable_LeavesNothing_AndLogsNoSecret(string fault)
    {
        _r2.Override = _ => fault == "network"
            ? throw new HttpRequestException("connection refused")
            : FakeR2.Error((HttpStatusCode)int.Parse(fault, System.Globalization.CultureInfo.InvariantCulture), "Fault");
        var key = NewKey();

        await Assert.ThrowsAsync<FileStoreUnavailableException>(() => _store.WriteAsync(key, new MemoryStream([1, 2, 3])));
        await Assert.ThrowsAsync<FileStoreUnavailableException>(() => _store.OpenReadAsync(key));
        await Assert.ThrowsAsync<FileStoreUnavailableException>(() => _store.DeleteAsync(key));

        Assert.Empty(_r2.Objects);
        Assert.InRange(_r2.Requests.Count, 4, 12); // at most two retries each (the failed write is also verified)
        AssertNoTemporaryFile();
        Assert.NotEmpty(_logger.Messages);
        Assert.All(_logger.Messages, message =>
        {
            Assert.Contains(key, message, StringComparison.Ordinal);
            foreach (var secret in new[] { FakeR2.SecretAccessKey, FakeR2.AccessKeyId, FakeR2.AccountId, FakeR2.Bucket, "cloudflarestorage", "connection refused" })
            {
                Assert.DoesNotContain(secret, message, StringComparison.Ordinal);
            }
        });
    }

    // ---------------------------------------------------------------- ambiguous write failures

    [Fact]
    public async Task Write_CommittedButTheResponseWasLost_TheRetryGets412_IdenticalBytes_Succeeds()
    {
        var key = NewKey();
        var bytes = RandomNumberGenerator.GetBytes(200_000);
        var puts = 0;
        _r2.AfterHandled = (request, answer) =>
            request.Method == "PUT" && Interlocked.Increment(ref puts) == 1 ? throw new HttpRequestException("response lost") : answer;
        TrackingStream? verified = null;
        _r2.ResponseBody = stored => verified = new TrackingStream(stored);

        await _store.WriteAsync(key, new MemoryStream(bytes));

        Assert.Equal(bytes, _r2.Objects[key]);
        Assert.Equal(["PUT", "PUT", "GET"], _r2.Requests.Select(request => request.Method)); // committed, SDK retry, read-back
        Assert.Contains(_logger.Messages, message => message.Contains("already exists", StringComparison.Ordinal)); // the retry met 412
        Assert.Contains(_logger.Messages, message => message.Contains("verified identical", StringComparison.Ordinal));
        Assert.True(verified!.Disposed);
        AssertNoTemporaryFile();
    }

    [Fact]
    public async Task Write_CommittedButEveryResponseWasLost_IdenticalBytes_Succeeds()
    {
        var key = NewKey();
        var bytes = RandomNumberGenerator.GetBytes(5_000);
        _r2.AfterHandled = (request, answer) => request.Method == "PUT" ? throw new HttpRequestException("response lost") : answer;

        await _store.WriteAsync(key, new MemoryStream(bytes));

        Assert.Equal(bytes, _r2.Objects[key]);
        Assert.Equal("GET", _r2.Requests.Last().Method);
        AssertNoTemporaryFile();
    }

    [Fact]
    public async Task Write_FailingBeforeAnythingWasStored_PropagatesTheOriginalFailure()
    {
        var key = NewKey();
        _r2.Override = request => request.Method == HttpMethod.Put ? throw new HttpRequestException("connection refused") : null;

        var failure = await Assert.ThrowsAsync<FileStoreUnavailableException>(() => _store.WriteAsync(key, new MemoryStream([1, 2, 3])));

        Assert.Equal("Writing to file storage failed.", failure.Message);
        Assert.IsType<HttpRequestException>(failure.InnerException);
        Assert.Empty(_r2.Objects);
        Assert.Equal("GET", _r2.Requests.Last().Method); // checked, found nothing
        Assert.DoesNotContain(_r2.Requests, request => request.Method == "DELETE");
        AssertNoTemporaryFile();
    }

    public static TheoryData<string> DifferentObjects => ["same-length", "shorter", "longer", "much-longer", "empty"];

    [Theory]
    [MemberData(nameof(DifferentObjects))]
    public async Task Write_412_WithADifferentExistingObject_FailsClosed_AndNeverDeletesOrOverwritesIt(string kind)
    {
        var key = NewKey();
        var bytes = RandomNumberGenerator.GetBytes(100_000);
        var existing = kind switch
        {
            "same-length" => bytes.Select(value => (byte)(value ^ 1)).ToArray(),
            "shorter" => bytes[..99_999],
            "longer" => [.. bytes, 0],
            "much-longer" => [.. bytes, .. new byte[1024 * 1024]], // the read-back must stop, not fetch the whole object
            _ => [],
        };
        _r2.Objects[key] = existing;
        TrackingStream? verified = null;
        _r2.ResponseBody = stored => verified = new TrackingStream(stored);

        // OB-61: a conflict (the caller quarantines the key), still a storage failure for every other caller.
        var failure = await Assert.ThrowsAsync<FileStoreConflictException>(() => _store.WriteAsync(key, new MemoryStream(bytes)));

        Assert.IsAssignableFrom<FileStoreUnavailableException>(failure);
        Assert.Contains("different content", failure.Message, StringComparison.Ordinal);
        Assert.IsType<FileStoreUnavailableException>(failure.InnerException); // the original failure (412) is kept inside
        Assert.Equal(existing, _r2.Objects[key]);
        Assert.Equal(["PUT", "GET"], _r2.Requests.Select(request => request.Method));
        Assert.True(verified!.Disposed);
        Assert.True(verified.BytesRead <= bytes.Length + (64 * 1024), "The read-back must stop soon after the expected length.");
        AssertNoTemporaryFile();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Write_WhenTheReadBackFails_TheOriginalFailureStaysPrimary_AndNothingSecretIsLogged(bool existingObject)
    {
        var key = NewKey();
        if (existingObject)
        {
            _r2.Objects[key] = [7, 7, 7];
        }
        else
        {
            _r2.Override = request => request.Method == HttpMethod.Put ? throw new HttpRequestException("connection refused") : null;
        }

        var reads = _r2.Override;
        _r2.Override = request => request.Method == HttpMethod.Get ? FakeR2.Error(HttpStatusCode.InternalServerError, "InternalError") : reads?.Invoke(request);

        var failure = await Assert.ThrowsAsync<FileStoreUnavailableException>(() => _store.WriteAsync(key, new MemoryStream([1, 2, 3])));

        Assert.Equal(existingObject ? "The object already exists; it is never overwritten." : "Writing to file storage failed.", failure.Message);
        Assert.Equal(existingObject ? [7, 7, 7] : null, _r2.Objects.GetValueOrDefault(key));
        Assert.DoesNotContain(_r2.Requests, request => request.Method == "DELETE");
        var verification = Assert.Single(_logger.Messages, message => message.Contains("verifying", StringComparison.Ordinal));
        Assert.Contains("status 500, code InternalError", verification, StringComparison.Ordinal);
        Assert.All(_logger.Messages, message =>
        {
            foreach (var secret in new[] { FakeR2.SecretAccessKey, FakeR2.AccessKeyId, FakeR2.AccountId, FakeR2.Bucket, "cloudflarestorage", "connection refused" })
            {
                Assert.DoesNotContain(secret, message, StringComparison.Ordinal);
            }
        });
        AssertNoTemporaryFile();
    }

    [Fact]
    public async Task Write_ANonAmbiguousSuccess_IsOnePut_WithNoReadBack()
    {
        await _store.WriteAsync(NewKey(), new MemoryStream([1, 2, 3]));

        Assert.Equal(["PUT"], _r2.Requests.Select(request => request.Method));
    }

    // ---------------------------------------------------------------- bounded read-back

    /// <summary>
    /// An upload whose every response was lost, so the read-back decides; the object WAS stored with these very bytes,
    /// so only a read-back that is cut short can turn it into a failure.
    /// </summary>
    private (string Key, byte[] Bytes) StoredButEveryPutResponseLost()
    {
        var key = NewKey();
        var bytes = RandomNumberGenerator.GetBytes(50_000);
        _r2.AfterHandled = (request, answer) => request.Method == "PUT" ? throw new HttpRequestException("response lost") : answer;
        return (key, bytes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Write_WhenTheReadBackBodyStalls_TheDeadlineEndsIt_AndTheOriginalFailureStands(bool bodyHonoursCancellation)
    {
        var (key, bytes) = StoredButEveryPutResponseLost();
        StallingStream? body = null;
        _r2.ResponseBody = stored => body = new StallingStream(stored[..1_000], bodyHonoursCancellation);
        using var store = _r2.Store(_temporary, _logger, TimeSpan.FromMilliseconds(300));
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var failure = await Assert.ThrowsAsync<FileStoreUnavailableException>(() => Within(store.WriteAsync(key, new MemoryStream(bytes))));

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "The deadline must end a stalled read-back.");
        Assert.Equal("Writing to file storage failed.", failure.Message); // the original failure, not a timeout
        Assert.IsType<HttpRequestException>(failure.InnerException);
        Assert.True(body!.Stalled);
        Assert.True(body.Disposed); // released even when the body ignores the token: the deadline disposes the response
        Assert.Contains(_logger.Messages, message => message.Contains("timed out", StringComparison.Ordinal));
        Assert.Equal(bytes, _r2.Objects[key]); // never deleted
        Assert.DoesNotContain(_r2.Requests, request => request.Method == "DELETE");
        AssertNoTemporaryFile();
    }

    [Fact]
    public async Task Write_WhenThePutStallsPastItsDeadline_ItIsAStorageFailure_ReadBack_AndNothingIsDeleted()
    {
        var key = NewKey();
        var bytes = RandomNumberGenerator.GetBytes(10_000);
        _r2.BeforeAnswer = (request, token) => request.Method == "PUT" ? Task.Delay(Timeout.Infinite, token) : Task.CompletedTask;
        using var store = _r2.Store(_temporary, _logger, writeTimeout: TimeSpan.FromMilliseconds(300));

        var failure = await Assert.ThrowsAsync<FileStoreUnavailableException>(() => Within(store.WriteAsync(key, new MemoryStream(bytes))));

        // Not the caller's cancellation: a storage failure, read back (absent), so the original failure stands.
        Assert.Equal("Writing to file storage failed.", failure.Message);
        Assert.IsAssignableFrom<OperationCanceledException>(failure.InnerException);
        Assert.Equal(["PUT", "GET"], _r2.Requests.Select(request => request.Method));
        Assert.False(_r2.Objects.ContainsKey(key));
        Assert.DoesNotContain(_r2.Requests, request => request.Method == "DELETE");
        AssertNoTemporaryFile();
    }

    [Fact]
    public async Task Write_WhenTheReadBackHeadersNeverArrive_TheDeadlineEndsIt_AndTheOriginalFailureStands()
    {
        var (key, bytes) = StoredButEveryPutResponseLost();
        _r2.BeforeAnswer = (request, token) => request.Method == "GET" ? Task.Delay(Timeout.Infinite, token) : Task.CompletedTask;
        using var store = _r2.Store(_temporary, _logger, TimeSpan.FromMilliseconds(300));

        var failure = await Assert.ThrowsAsync<FileStoreUnavailableException>(() => Within(store.WriteAsync(key, new MemoryStream(bytes))));

        Assert.Equal("Writing to file storage failed.", failure.Message);
        Assert.IsType<HttpRequestException>(failure.InnerException);
        Assert.Contains(_logger.Messages, message => message.Contains("timed out", StringComparison.Ordinal));
        Assert.Equal(bytes, _r2.Objects[key]);
        Assert.DoesNotContain(_r2.Requests, request => request.Method == "DELETE");
        AssertNoTemporaryFile();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Write_CallerCancelsDuringTheReadBackBody_StaysACancellation_AndReleasesTheResponse(bool bodyHonoursCancellation)
    {
        var (key, bytes) = StoredButEveryPutResponseLost();
        using var caller = new CancellationTokenSource();
        StallingStream? body = null;
        _r2.ResponseBody = stored => body = new StallingStream(stored[..1_000], bodyHonoursCancellation, onStall: caller.Cancel);

        // The store's own deadline (60 s) is far away: only the caller's cancellation can end this read-back.
        var cancelled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Within(_store.WriteAsync(key, new MemoryStream(bytes), caller.Token)));

        Assert.Equal(caller.Token, cancelled.CancellationToken);
        Assert.True(body!.Disposed);
        AssertCancelledWithoutSideEffects(key, bytes);
    }

    [Fact]
    public async Task Write_CallerCancelsWhileTheReadBackWaitsForHeaders_StaysACancellation()
    {
        var (key, bytes) = StoredButEveryPutResponseLost();
        using var caller = new CancellationTokenSource();
        _r2.BeforeAnswer = async (request, token) =>
        {
            if (request.Method == "GET")
            {
                await caller.CancelAsync();
                await Task.Delay(Timeout.Infinite, token);
            }
        };

        var cancelled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Within(_store.WriteAsync(key, new MemoryStream(bytes), caller.Token)));

        Assert.Equal(caller.Token, cancelled.CancellationToken);
        AssertCancelledWithoutSideEffects(key, bytes);
    }

    private void AssertCancelledWithoutSideEffects(string key, byte[] bytes)
    {
        Assert.Equal(bytes, _r2.Objects[key]); // left as it is: cancellation never deletes
        Assert.DoesNotContain(_r2.Requests, request => request.Method == "DELETE");
        Assert.DoesNotContain(_logger.Messages, message => message.Contains("timed out", StringComparison.Ordinal) || message.Contains("verifying", StringComparison.Ordinal));
        AssertNoTemporaryFile();
    }

    /// <summary>Fails the test instead of hanging it if a stalled operation is never ended.</summary>
    private static async Task Within(Task operation)
    {
        if (await Task.WhenAny(operation, Task.Delay(TimeSpan.FromSeconds(30))) != operation)
        {
            Assert.Fail("The operation was still running after 30 s: the stall was never ended.");
        }

        await operation;
    }

    // ---------------------------------------------------------------- reads and deletes

    [Fact]
    public async Task Read_StreamsTheObject_WithoutBufferingIt_AndDisposingReleasesTheResponse()
    {
        var key = NewKey();
        var bytes = RandomNumberGenerator.GetBytes(4_000_000);
        _r2.Objects[key] = bytes;
        TrackingStream? body = null;
        _r2.ResponseBody = stored => body = new TrackingStream(stored);

        var stream = await _store.OpenReadAsync(key);
        Assert.NotNull(stream);
        var first = new byte[1000];
        await stream.ReadExactlyAsync(first);

        Assert.Equal(bytes[..1000], first);
        Assert.InRange(body!.BytesRead, 1000, bytes.Length / 2); // streamed, not read whole
        await stream.DisposeAsync();
        Assert.True(body.Disposed);

        var request = Assert.Single(_r2.Requests);
        Assert.Equal("GET", request.Method);
        Assert.DoesNotContain(request.Headers.Keys, name => name.Equals("x-amz-checksum-mode", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Read_TheWholeObject_RoundTrips()
    {
        var key = NewKey();
        var bytes = RandomNumberGenerator.GetBytes(250_000);
        await _store.WriteAsync(key, new MemoryStream(bytes));

        await using var stream = await _store.OpenReadAsync(key);
        using var copy = new MemoryStream();
        await stream!.CopyToAsync(copy);

        Assert.Equal(bytes, copy.ToArray());
    }

    [Fact]
    public async Task Read_AMissingObject_IsNull_AndDelete_IsIdempotent()
    {
        var key = NewKey();
        Assert.Null(await _store.OpenReadAsync(key));

        await _store.WriteAsync(key, new MemoryStream([1]));
        await _store.DeleteAsync(key);
        await _store.DeleteAsync(key);

        Assert.Empty(_r2.Objects);
        Assert.Null(await _store.OpenReadAsync(key));
        _r2.Override = request => request.Method == HttpMethod.Delete ? FakeR2.Error(HttpStatusCode.NotFound, "NoSuchKey") : null;
        await _store.DeleteAsync(key);
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("content-assets/../../outside")]
    [InlineData("content-assets/0123456789ABCDEF0123456789ABCDEF")]
    [InlineData("content-assets/0123456789abcdef0123456789abcdef?x=1")]
    [InlineData("")]
    public async Task EveryOperation_RefusesAKeyNotInTheGeneratedFormat_BeforeAnyRequest(string key)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _store.WriteAsync(key, new MemoryStream([1])));
        await Assert.ThrowsAsync<ArgumentException>(() => _store.OpenReadAsync(key));
        await Assert.ThrowsAsync<ArgumentException>(() => _store.DeleteAsync(key));
        Assert.Empty(_r2.Requests);
    }

    // ---------------------------------------------------------------- configuration

    [Fact]
    public void CreateClient_UsesOnlyTheAccountEndpoint_RegionAuto_PathStyle_AndChecksumsOnlyWhenRequired()
    {
        using var client = R2FileStore.CreateClient(FakeR2.Options());
        var config = (AmazonS3Config)client.Config;

        Assert.Equal($"https://{FakeR2.AccountId}.r2.cloudflarestorage.com", config.ServiceURL.TrimEnd('/'));
        Assert.Equal("auto", config.AuthenticationRegion);
        Assert.True(config.ForcePathStyle);
        Assert.True(config.IgnoreConfiguredEndpointUrls);
        Assert.Equal(RequestChecksumCalculation.WHEN_REQUIRED, config.RequestChecksumCalculation);
        Assert.Equal(ResponseChecksumValidation.WHEN_REQUIRED, config.ResponseChecksumValidation);
        Assert.Equal(RequestRetryMode.Standard, config.RetryMode);
        Assert.Equal(R2FileStore.MaxErrorRetry, config.MaxErrorRetry);
        Assert.Equal(R2FileStore.AttemptTimeout, config.Timeout);
    }

    [Fact]
    public void Budget_TheWriteDeadlineCoversEveryAttemptAndBackoff_AndBothStoreDeadlinesAreTheBudgetStages()
    {
        // OB-61: the upload and copy deadlines count StorageWrite + ReadBack per object; the store enforces exactly them.
        var attempts = R2FileStore.MaxErrorRetry + 1;
        Assert.True((attempts * R2FileStore.AttemptTimeout) + (R2FileStore.MaxErrorRetry * R2FileStore.MaxRetryBackoff) <= R2FileStore.WriteTimeout);
        Assert.Equal(ContentOperationBudget.StorageWrite, R2FileStore.WriteTimeout);
        Assert.Equal(ContentOperationBudget.ReadBack, R2FileStore.DefaultVerificationTimeout);
    }

    [Fact]
    public void Register_R2_ChoosesTheR2Store()
    {
        using var services = Build(Valid());
        Assert.IsType<R2FileStore>(services.GetRequiredService<IFileStore>());
    }

    public static TheoryData<string, string?> InvalidSettings => new()
    {
        { "AccountId", null },
        { "AccountId", "0123456789ABCDEF0123456789ABCDEF" },
        { "AccountId", "evil.example.com/0123456789abcdef" },
        { "Bucket", null },
        { "Bucket", "Prod_Bucket" },
        { "Bucket", "a" },
        { "Bucket", "bucket/../other" },
        { "AccessKeyId", null },
        { "AccessKeyId", "short" },
        { "SecretAccessKey", null },
        { "SecretAccessKey", "with whitespace inside the secret value" },
        { "TemporaryPath", "relative/uploads" },
    };

    [Theory]
    [MemberData(nameof(InvalidSettings))]
    public void Register_AnInvalidR2Setting_StopsTheHost(string name, string? value)
    {
        var settings = Valid();
        settings[$"FileStorage:R2:{name}"] = value;
        using var services = Build(settings);
        Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptions<FileStorageOptions>>().Value);
    }

    [Fact]
    public void Register_AnUnknownR2Key_StopsTheHost()
    {
        var settings = Valid();
        settings["FileStorage:R2:ServiceUrl"] = "https://elsewhere.example";
        using var services = Build(settings);
        Assert.Throws<InvalidOperationException>(() => services.GetRequiredService<IOptions<FileStorageOptions>>().Value);
    }

    [Theory]
    [InlineData("SecretAccessKey")]
    [InlineData("AccessKeyId")]
    public void Register_ACredentialFromAnAppSettingsFile_StopsTheHost(string name)
    {
        Directory.CreateDirectory(_temporary);
        var file = Path.Combine(_temporary, "appsettings.Development.json");
        File.WriteAllText(file, $$"""{ "FileStorage": { "R2": { "{{name}}": "{{new string('x', 40)}}" } } }""", Encoding.UTF8);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(Without(Valid(), $"FileStorage:R2:{name}")).AddJsonFile(file).Build();

        using var services = Build(configuration);
        var failure = Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptions<FileStorageOptions>>().Value);
        Assert.Contains("never from an appsettings file", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(new string('x', 40), failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Register_CredentialsFromAnotherSource_OverridingAnAppSettingsFile_AreAccepted()
    {
        Directory.CreateDirectory(_temporary);
        var file = Path.Combine(_temporary, "appsettings.json");
        File.WriteAllText(file, """{ "FileStorage": { "R2": { "SecretAccessKey": "" } } }""", Encoding.UTF8);
        var configuration = new ConfigurationBuilder().AddJsonFile(file).AddInMemoryCollection(Valid()).Build();

        using var services = Build(configuration);
        Assert.IsType<R2FileStore>(services.GetRequiredService<IFileStore>());
    }

    // ---------------------------------------------------------------- helpers

    private static string NewKey() => StorageKeys.ContentAsset(Guid.NewGuid());

    private void AssertNoTemporaryFile() =>
        Assert.True(!Directory.Exists(_temporary) || Directory.GetFiles(_temporary).Length == 0, "A temporary upload file was left behind.");

    private Dictionary<string, string?> Valid() => new()
    {
        ["FileStorage:Provider"] = "R2",
        ["FileStorage:R2:AccountId"] = FakeR2.AccountId,
        ["FileStorage:R2:Bucket"] = FakeR2.Bucket,
        ["FileStorage:R2:AccessKeyId"] = FakeR2.AccessKeyId,
        ["FileStorage:R2:SecretAccessKey"] = FakeR2.SecretAccessKey,
        ["FileStorage:R2:TemporaryPath"] = _temporary,
    };

    private static Dictionary<string, string?> Without(Dictionary<string, string?> settings, string key)
    {
        settings.Remove(key);
        return settings;
    }

    private static ServiceProvider Build(Dictionary<string, string?> settings) =>
        Build(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());

    private static ServiceProvider Build(IConfigurationRoot configuration)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        FileStorageOptions.Register(services, configuration);
        return services.BuildServiceProvider();
    }

    /// <summary>Like a request body: forward-only, length unknown.</summary>
    /// <summary>
    /// Serves <paramref name="prefix"/>, then stalls: until cancelled (when it honours the token) or only until it is
    /// disposed (a body that ignores cancellation).
    /// </summary>
    private sealed class StallingStream(byte[] prefix, bool honoursCancellation, Action? onStall = null) : Stream
    {
        private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _position;

        public bool Stalled { get; private set; }

        public bool Disposed => _disposed.Task.IsCompleted;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_position < prefix.Length)
            {
                var count = Math.Min(buffer.Length, prefix.Length - _position);
                prefix.AsMemory(_position, count).CopyTo(buffer);
                _position += count;
                return count;
            }

            Stalled = true;
            onStall?.Invoke();
            await (honoursCancellation ? _disposed.Task.WaitAsync(cancellationToken) : _disposed.Task);
            throw new ObjectDisposedException(nameof(StallingStream));
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("Reads must be asynchronous.");

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            _disposed.TrySetResult();
            base.Dispose(disposing);
        }
    }

    private sealed class NonSeekableStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    private sealed class FailingStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => 0; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("The client went away.");

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new IOException("The client went away.");

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>A response body that counts what was read from it and whether it was disposed.</summary>
    private sealed class TrackingStream(byte[] bytes) : MemoryStream(bytes)
    {
        public long BytesRead { get; private set; }

        public bool Disposed { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = base.Read(buffer, offset, Math.Min(count, 16 * 1024));
            BytesRead += read;
            return read;
        }

        // Counted only in Read(byte[], ...): MemoryStream.Read(Span) on a derived type routes through it, so counting
        // here as well would count every byte twice.
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var chunk = new byte[Math.Min(buffer.Length, 16 * 1024)];
            var read = Read(chunk, 0, chunk.Length);
            chunk.AsSpan(0, read).CopyTo(buffer.Span);
            return ValueTask.FromResult(read);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    internal sealed class CapturingLogger : ILogger<R2FileStore>
    {
        public System.Collections.Concurrent.ConcurrentQueue<string> Messages { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Enqueue(formatter(state, exception));
    }
}
