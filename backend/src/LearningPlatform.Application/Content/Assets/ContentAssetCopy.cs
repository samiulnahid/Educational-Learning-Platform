using System.Security.Cryptography;
using LearningPlatform.Application.Common.Storage;
using LearningPlatform.Application.Content.Assets.Objects;

namespace LearningPlatform.Application.Content.Assets;

/// <summary>
/// A stored object does not match its recorded size or SHA-256 (OB-61). A server fault: the copy is abandoned and
/// removed, and the error surfaces as a generic 500 (logged by the API's exception handler).
/// </summary>
public sealed class ContentAssetIntegrityException(string message) : Exception(message);

/// <summary>
/// A forward-only, read-only view of a stored object that verifies it while it is copied: never more than the
/// recorded size, and at the end exactly that size and the recorded SHA-256. A mismatch throws
/// <see cref="ContentAssetIntegrityException"/> from the read, so the store abandons the write (no object is kept).
/// Synchronous reads are not supported.
/// </summary>
public sealed class VerifiedCopyStream(Stream inner, long expectedSize, byte[] expectedSha256) : Stream
{
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private long _read;
    private bool _verified;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => _read;
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.IsEmpty || _verified)
        {
            return 0;
        }

        // Never read more than one byte past the recorded size.
        var allowed = (int)Math.Min(buffer.Length, expectedSize + 1 - _read);
        var read = await inner.ReadAsync(buffer[..Math.Max(allowed, 1)], cancellationToken).ConfigureAwait(false);
        if (read == 0)
        {
            Verify();
            return 0;
        }

        _read += read;
        if (_read > expectedSize)
        {
            throw new ContentAssetIntegrityException("The stored object is larger than recorded.");
        }

        _hash.AppendData(buffer.Span[..read]);
        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException("Synchronous reads are not supported; use ReadAsync.");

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
            _hash.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Verify()
    {
        _verified = true;
        if (_read != expectedSize || !CryptographicOperations.FixedTimeEquals(_hash.GetHashAndReset(), expectedSha256))
        {
            throw new ContentAssetIntegrityException("The stored object does not match its recorded size and digest.");
        }
    }
}

/// <summary>
/// Removal of objects nothing references any more (a refused or failed write; a deleted or uncommitted row). Each delete
/// has its own short limit (<see cref="ContentOperationBudget.QuietDelete"/>), not the request's token: a cancelled or
/// timed-out request still cleans up what it stored. A failed delete is harmless (OB-61): the object stays tracked in
/// the database and the Worker's cleanup deletes it later.
/// </summary>
public static class ContentAssetCleanup
{
    /// <summary>Deletes one object within the limit; <c>false</c> when it failed or timed out (the store logs failures).</summary>
    public static async Task<bool> TryRemoveAsync(IFileStore store, string key, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(timeProvider);
        using var limit = new CancellationTokenSource(ContentOperationBudget.QuietDelete, timeProvider);
        try
        {
            await store.DeleteAsync(key, limit.Token);
            return true;
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FileStoreUnavailableException)
        {
            return false;
        }
    }

    /// <summary>Deletes each object, one after another, each within its own limit, ignoring failures.</summary>
    public static async Task RemoveQuietlyAsync(IFileStore store, IEnumerable<string> keys, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(keys);
        foreach (var key in keys)
        {
            await TryRemoveAsync(store, key, timeProvider);
        }
    }
}
