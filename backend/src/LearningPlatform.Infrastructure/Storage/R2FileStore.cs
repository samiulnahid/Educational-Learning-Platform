using System.Net;
using System.Security.Cryptography;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using LearningPlatform.Application.Common.Storage;
using LearningPlatform.Application.Content.Assets;
using LearningPlatform.Application.Content.Assets.Objects;
using Microsoft.Extensions.Logging;

namespace LearningPlatform.Infrastructure.Storage;

/// <summary>
/// <see cref="IFileStore"/> on a private Cloudflare R2 bucket through its S3-compatible API (OB-61 part 4). Safety:
/// <list type="bullet">
/// <item>Only keys in the generated format are accepted (<see cref="StorageKeys.IsValid"/>), before any request.</item>
/// <item>A write first streams the content to a private temporary file (owner-only, deleted on close; never the whole
/// file in memory) to learn its exact length and MD5, then sends ONE unchunked <c>PutObject</c> with
/// <c>Content-Length</c>, <c>Content-MD5</c> (R2 refuses a body that does not match) and <c>If-None-Match: *</c>, so
/// an existing object is never overwritten. A single PUT is atomic (all of the object or none of it), but a failed
/// request does not prove that nothing was stored: see the next item. Payload signing
/// and the SDK's default checksums are off, as R2 requires (no streaming SigV4, no <c>x-amz-checksum-*</c>).</item>
/// <item>An upload that fails in any storage way may still have been committed by R2 (a lost response, a retry
/// that then meets its own object with 412). Before reporting the failure, the store reads the object back, streamed,
/// and compares its exact length and SHA-256 with the staged upload: identical bytes mean success; no object means the
/// original failure; different bytes fail closed (<see cref="FileStoreConflictException"/>) and are left untouched; a failed or timed-out check keeps the
/// original failure. The check has its own deadline (<see cref="DefaultVerificationTimeout"/>) linked to the caller's
/// token; the caller's cancellation stays a cancellation. Nothing is ever deleted or overwritten because an upload
/// failed.</item>
/// <item>Reads stream the response body; disposing the returned stream releases the response.</item>
/// <item>Errors are logged with the key, the HTTP status and the S3 error code only (never the endpoint, bucket,
/// credentials or exception text) and surface as <see cref="FileStoreUnavailableException"/>.</item>
/// </list>
/// </summary>
internal sealed partial class R2FileStore : IFileStore, IDisposable
{
    /// <summary>The largest object this store writes: the content file limit (the callers enforce it first).</summary>
    internal const long MaxObjectBytes = ContentAssetFiles.MaxSizeBytes;

    private const int BufferSize = 81920;

    /// <summary>
    /// The deadline of the read-back after a failed write: the whole GET (with the SDK's retries) and reading the body.
    /// Generous for the largest object (25 MiB); it bounds how long a stalled connection can hold the request. It is the
    /// read-back stage of the content operation budget (OB-61, <see cref="ContentOperationBudget.ReadBack"/>).
    /// </summary>
    internal static readonly TimeSpan DefaultVerificationTimeout = ContentOperationBudget.ReadBack;

    /// <summary>
    /// The deadline of one PUT with the SDK's retries (OB-61, <see cref="ContentOperationBudget.StorageWrite"/>): at most
    /// <see cref="MaxErrorRetry"/> + 1 attempts of at most <see cref="AttemptTimeout"/> each, with the Standard mode's
    /// backoff (at most 20 s per retry) between them: 3 × 100 + 2 × 20 = 340 s, within 360 s. A PUT cut short by it is
    /// a storage failure like any other: the object is read back before the failure is reported.
    /// </summary>
    internal static readonly TimeSpan WriteTimeout = ContentOperationBudget.StorageWrite;

    /// <summary>The SDK's per-attempt timeout.</summary>
    internal static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(100);

    /// <summary>The SDK's retries after a first failed attempt.</summary>
    internal const int MaxErrorRetry = 2;

    /// <summary>The longest backoff before one retry in the SDK's Standard retry mode.</summary>
    internal static readonly TimeSpan MaxRetryBackoff = TimeSpan.FromSeconds(20);

    private readonly IAmazonS3 _client;
    private readonly string _bucket;
    private readonly string _temporaryDirectory;
    private readonly ILogger<R2FileStore> _logger;
    private readonly TimeSpan _verificationTimeout;
    private readonly TimeSpan _writeTimeout;

    public R2FileStore(
        IAmazonS3 client, string bucket, string temporaryDirectory, ILogger<R2FileStore> logger,
        TimeSpan? verificationTimeout = null, TimeSpan? writeTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(temporaryDirectory);
        var timeout = verificationTimeout ?? DefaultVerificationTimeout;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero, nameof(verificationTimeout));
        var putTimeout = writeTimeout ?? WriteTimeout;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(putTimeout, TimeSpan.Zero, nameof(writeTimeout));
        _client = client;
        _bucket = bucket;
        _temporaryDirectory = Path.GetFullPath(temporaryDirectory);
        _logger = logger;
        _verificationTimeout = timeout;
        _writeTimeout = putTimeout;
    }

    /// <summary>The default private directory for upload spooling: a subdirectory of the system temporary directory.</summary>
    internal static string DefaultTemporaryDirectory => Path.Combine(Path.GetTempPath(), "learning-platform-r2-uploads");

    /// <summary>
    /// The S3 client for R2: the account endpoint only (endpoint settings from the environment or shared config files
    /// are ignored), region <c>auto</c>, path-style addressing, and checksums only where an operation requires one.
    /// </summary>
    internal static AmazonS3Client CreateClient(R2FileStorageOptions options, HttpClientFactory? httpClientFactory = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        var config = new AmazonS3Config
        {
            ServiceURL = options.Endpoint,
            AuthenticationRegion = R2FileStorageOptions.Region,
            ForcePathStyle = true,
            IgnoreConfiguredEndpointUrls = true,
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
            Timeout = AttemptTimeout,
            MaxErrorRetry = MaxErrorRetry,
            RetryMode = RequestRetryMode.Standard,
        };
        if (httpClientFactory is not null)
        {
            config.HttpClientFactory = httpClientFactory;
        }

        return new AmazonS3Client(new BasicAWSCredentials(options.AccessKeyId, options.SecretAccessKey), config);
    }

    public async Task WriteAsync(string key, Stream content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        Validate(key);

        // Read errors of the content (a rejected upload, a client that went away) propagate unchanged.
        await using var spool = await SpoolAsync(key, content, cancellationToken);
        var request = new PutObjectRequest
        {
            BucketName = _bucket,
            Key = key,
            InputStream = spool.File,
            AutoCloseStream = false,
            AutoResetStreamPosition = true,
            ContentType = "application/octet-stream",
            IfNoneMatch = "*",
            UseChunkEncoding = false,
            DisablePayloadSigning = true,
            DisableDefaultChecksumValidation = true,
        };
        request.Headers.ContentLength = spool.Length;
        request.Headers.ContentMD5 = spool.Md5;

        try
        {
            // The whole PUT, retries included, ends at WriteTimeout; that cancellation is a storage failure (the filter
            // tests the caller's token only), so the object is read back as after any other failure.
            using var put = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            put.CancelAfter(_writeTimeout);
            await _client.PutObjectAsync(request, put.Token);
            return;
        }
        catch (Exception exception) when (IsStorageFailure(exception, cancellationToken))
        {
            var failure = WriteFailure(key, exception);

            // The failure is ambiguous: R2 may have committed this very upload (for example a lost response, then a
            // retry refused with 412 by its own object). Only proven-identical bytes turn it into a success.
            switch (await VerifyStoredAsync(key, spool, cancellationToken))
            {
                case StoredObject.Identical:
                    LogConfirmedAfterFailure(_logger, key);
                    return;
                case StoredObject.Different:
                    throw new FileStoreConflictException("An object with different content exists under the key; it was left untouched.", failure);
                default:
                    throw failure;
            }
        }
    }

    /// <summary>The upload's own failure, logged (a 412 names the existing object).</summary>
    private FileStoreUnavailableException WriteFailure(string key, Exception exception)
    {
        if (exception is AmazonS3Exception { StatusCode: HttpStatusCode.PreconditionFailed })
        {
            LogAlreadyExists(_logger, key);
            return new FileStoreUnavailableException("The object already exists; it is never overwritten.", exception);
        }

        LogFailed(_logger, "writing", key, StatusOf(exception), ErrorCodeOf(exception), exception.GetType().Name);
        return new FileStoreUnavailableException("Writing to file storage failed.", exception);
    }

    /// <summary>
    /// Reads the object under <paramref name="key"/> back, streamed through one fixed buffer (it stops within one buffer
    /// past the staged length), and compares its length and SHA-256 with the staged upload. Never deletes or writes.
    /// The check runs under its own deadline, linked to <paramref name="cancellationToken"/>; when the deadline fires,
    /// the response is also disposed, so a body that ignores cancellation cannot stall it. A failed or timed-out check
    /// is logged (status and code only) and reported as <see cref="StoredObject.Unknown"/>; the caller's own
    /// cancellation propagates as <see cref="OperationCanceledException"/>.
    /// </summary>
    private async Task<StoredObject> VerifyStoredAsync(string key, Spool spool, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_verificationTimeout);
        try
        {
            using var response = await _client.GetObjectAsync(new GetObjectRequest { BucketName = _bucket, Key = key }, deadline.Token);
            await using var abort = deadline.Token.UnsafeRegister(static state => ((IDisposable)state!).Dispose(), response);
            await using var body = response.ResponseStream;
            using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[BufferSize];
            long length = 0;
            int read;
            while ((read = await body.ReadAsync(buffer, deadline.Token)) > 0)
            {
                length += read;
                if (length > spool.Length)
                {
                    break;
                }

                sha256.AppendData(buffer, 0, read);
            }

            // A read the deadline cut short (a disposed body may simply end) proves nothing.
            deadline.Token.ThrowIfCancellationRequested();
            if (length == spool.Length && CryptographicOperations.FixedTimeEquals(sha256.GetHashAndReset(), spool.Sha256))
            {
                return StoredObject.Identical;
            }

            LogDifferentObject(_logger, key);
            return StoredObject.Different;
        }
        catch (Exception exception) when (cancellationToken.IsCancellationRequested)
        {
            // The caller cancelled: that stays a cancellation, whatever shape the interrupted read took.
            throw new OperationCanceledException("The write was cancelled while its result was being verified.", exception, cancellationToken);
        }
        catch (Exception) when (deadline.IsCancellationRequested)
        {
            LogVerificationTimedOut(_logger, key, (int)_verificationTimeout.TotalSeconds);
            return StoredObject.Unknown;
        }
        catch (AmazonS3Exception exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return StoredObject.Absent;
        }
        catch (Exception exception) when (exception is AmazonServiceException or AmazonClientException or HttpRequestException or IOException or OperationCanceledException)
        {
            LogVerificationFailed(_logger, key, StatusOf(exception), ErrorCodeOf(exception), exception.GetType().Name);
            return StoredObject.Unknown;
        }
    }

    public async Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken = default)
    {
        Validate(key);
        try
        {
            var response = await _client.GetObjectAsync(new GetObjectRequest { BucketName = _bucket, Key = key }, cancellationToken);
            return new ObjectReadStream(response);
        }
        catch (AmazonS3Exception exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            LogMissingObject(_logger, key);
            return null;
        }
        catch (Exception exception) when (IsStorageFailure(exception, cancellationToken))
        {
            LogFailed(_logger, "reading", key, StatusOf(exception), ErrorCodeOf(exception), exception.GetType().Name);
            throw new FileStoreUnavailableException("Reading from file storage failed.", exception);
        }
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        Validate(key);
        try
        {
            await _client.DeleteObjectAsync(new DeleteObjectRequest { BucketName = _bucket, Key = key }, cancellationToken);
        }
        catch (AmazonS3Exception exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            // Already gone: deleting is idempotent.
        }
        catch (Exception exception) when (IsStorageFailure(exception, cancellationToken))
        {
            LogFailed(_logger, "deleting", key, StatusOf(exception), ErrorCodeOf(exception), exception.GetType().Name);
            throw new FileStoreUnavailableException("Deleting from file storage failed.", exception);
        }
    }

    public void Dispose() => _client.Dispose();

    private static void Validate(string key)
    {
        if (!StorageKeys.IsValid(key))
        {
            throw new ArgumentException("The storage key is not in the generated format.", nameof(key));
        }
    }

    /// <summary>
    /// Copies <paramref name="content"/> to a new private temporary file (deleted when the spool is disposed, on every
    /// path), computing its length and MD5. Only temporary-file failures become <see cref="FileStoreUnavailableException"/>.
    /// </summary>
    private async Task<Spool> SpoolAsync(string key, Stream content, CancellationToken cancellationToken)
    {
        var file = Local(key, OpenTemporaryFile);
        try
        {
            using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[BufferSize];
            long length = 0;
            int read;
            while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
            {
                length += read;
                if (length > MaxObjectBytes)
                {
                    LogTooLarge(_logger, key);
                    throw new FileStoreUnavailableException("The object is larger than the store accepts.");
                }

                md5.AppendData(buffer, 0, read);
                sha256.AppendData(buffer, 0, read);
                await LocalAsync(key, () => file.WriteAsync(buffer.AsMemory(0, read), cancellationToken).AsTask());
            }

            await LocalAsync(key, () => file.FlushAsync(cancellationToken));
            file.Position = 0;
            return new Spool(file, length, Convert.ToBase64String(md5.GetHashAndReset()), sha256.GetHashAndReset());
        }
        catch
        {
            await file.DisposeAsync();
            throw;
        }
    }

    private FileStream OpenTemporaryFile()
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(_temporaryDirectory);
        }
        else
        {
            Directory.CreateDirectory(_temporaryDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.ReadWrite,
            Share = FileShare.None,
            Options = FileOptions.Asynchronous | FileOptions.DeleteOnClose,
            BufferSize = 0,
        };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        return new FileStream(Path.Combine(_temporaryDirectory, Guid.NewGuid().ToString("N")), options);
    }

    private T Local<T>(string key, Func<T> operation)
    {
        try
        {
            return operation();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogTemporaryFailed(_logger, key, exception.GetType().Name);
            throw new FileStoreUnavailableException("The upload could not be staged.", exception);
        }
    }

    private async Task LocalAsync(string key, Func<Task> operation)
    {
        try
        {
            await operation();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogTemporaryFailed(_logger, key, exception.GetType().Name);
            throw new FileStoreUnavailableException("The upload could not be staged.", exception);
        }
    }

    /// <summary>A storage-side failure; the caller's own cancellation is not one (it propagates).</summary>
    private static bool IsStorageFailure(Exception exception, CancellationToken cancellationToken) =>
        exception is AmazonServiceException or AmazonClientException or HttpRequestException or IOException
        || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    private static int? StatusOf(Exception exception) => exception is AmazonServiceException service ? (int)service.StatusCode : null;

    private static string? ErrorCodeOf(Exception exception) => exception is AmazonServiceException service ? service.ErrorCode : null;

    [LoggerMessage(Level = LogLevel.Error, Message = "File storage (R2): {Operation} object {Key} failed (status {Status}, code {ErrorCode}, {ExceptionType})")]
    private static partial void LogFailed(ILogger logger, string operation, string key, int? status, string? errorCode, string exceptionType);

    [LoggerMessage(Level = LogLevel.Error, Message = "File storage (R2): object {Key} already exists; it was not overwritten")]
    private static partial void LogAlreadyExists(ILogger logger, string key);

    [LoggerMessage(Level = LogLevel.Warning, Message = "File storage (R2): writing object {Key} failed, but the stored object was verified identical (length and SHA-256); the write succeeded")]
    private static partial void LogConfirmedAfterFailure(ILogger logger, string key);

    [LoggerMessage(Level = LogLevel.Error, Message = "File storage (R2): object {Key} exists with different content; it was left untouched")]
    private static partial void LogDifferentObject(ILogger logger, string key);

    [LoggerMessage(Level = LogLevel.Error, Message = "File storage (R2): verifying object {Key} after a failed write failed (status {Status}, code {ErrorCode}, {ExceptionType}); the write failure stands")]
    private static partial void LogVerificationFailed(ILogger logger, string key, int? status, string? errorCode, string exceptionType);

    [LoggerMessage(Level = LogLevel.Error, Message = "File storage (R2): verifying object {Key} after a failed write timed out after {Seconds} s; the write failure stands")]
    private static partial void LogVerificationTimedOut(ILogger logger, string key, int seconds);

    [LoggerMessage(Level = LogLevel.Error, Message = "File storage (R2): object {Key} is recorded but missing")]
    private static partial void LogMissingObject(ILogger logger, string key);

    [LoggerMessage(Level = LogLevel.Error, Message = "File storage (R2): object {Key} exceeds the store limit; nothing was sent")]
    private static partial void LogTooLarge(ILogger logger, string key);

    [LoggerMessage(Level = LogLevel.Error, Message = "File storage (R2): staging object {Key} in the temporary directory failed ({ExceptionType})")]
    private static partial void LogTemporaryFailed(ILogger logger, string key, string exceptionType);

    /// <summary>What a read-back after a failed write found.</summary>
    private enum StoredObject
    {
        Absent,
        Identical,
        Different,
        Unknown,
    }

    /// <summary>A staged upload: its temporary file (deleted on dispose), exact length, base64 MD5 and SHA-256.</summary>
    private sealed record Spool(FileStream File, long Length, string Md5, byte[] Sha256) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => File.DisposeAsync();
    }

    /// <summary>The body of a <c>GetObject</c> response, read forward only; disposing it releases the response.</summary>
    private sealed class ObjectReadStream(GetObjectResponse response) : Stream
    {
        private readonly Stream _inner = response.ResponseStream;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            _inner.ReadAsync(buffer, cancellationToken);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            _inner.ReadAsync(buffer, offset, count, cancellationToken);

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
                response.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
