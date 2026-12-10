using System.Security.Cryptography;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content.Assets;

/// <summary>Why an upload was rejected while it was read.</summary>
public enum ContentUploadRejection
{
    Empty,
    TooLarge,
    TypeMismatch,
}

/// <summary>Thrown from <see cref="ContentUploadStream"/> reads; the storage write is abandoned and leaves nothing behind.</summary>
public sealed class ContentUploadRejectedException(ContentUploadRejection reason)
    : Exception($"The upload was rejected: {reason}.")
{
    public ContentUploadRejection Reason { get; } = reason;
}

/// <summary>
/// A forward-only, read-only view of an upload that checks it while it is streamed to storage, so a file is never held
/// in memory: the first bytes must carry the signature of <paramref name="expected"/> (the type its extension names),
/// the size must stay within <see cref="ContentAssetFiles.MaxSizeBytes"/> (checked as bytes arrive, so an oversized
/// body is cut off at the limit), and an empty body is refused. The SHA-256 of the bytes is computed on the way.
/// Synchronous reads are not supported.
/// </summary>
public sealed class ContentUploadStream(Stream inner, ContentAssetKind expected) : Stream
{
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private byte[]? _pendingHeader;
    private int _pendingOffset;
    private bool _headerChecked;
    private bool _completed;
    private byte[]? _sha256;

    /// <summary>The bytes read so far.</summary>
    public long Length64 { get; private set; }

    /// <summary>The SHA-256 of the whole upload; available once the stream was read to its end.</summary>
    public byte[] Sha256 => _sha256 ?? throw new InvalidOperationException("The upload was not read to its end.");

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => Length64;
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.IsEmpty || _completed)
        {
            return 0;
        }

        if (!_headerChecked)
        {
            await CheckHeaderAsync(cancellationToken).ConfigureAwait(false);
        }

        int read;
        if (_pendingHeader is not null && _pendingOffset < _pendingHeader.Length)
        {
            read = Math.Min(buffer.Length, _pendingHeader.Length - _pendingOffset);
            _pendingHeader.AsSpan(_pendingOffset, read).CopyTo(buffer.Span);
            _pendingOffset += read;
        }
        else
        {
            // Never read past the limit + 1 byte: an oversized body is detected without consuming the rest of it.
            var allowed = (int)Math.Min(buffer.Length, ContentAssetFiles.MaxSizeBytes + 1 - Length64);
            read = await inner.ReadAsync(buffer[..Math.Max(allowed, 1)], cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                Complete();
                return 0;
            }
        }

        Length64 += read;
        if (Length64 > ContentAssetFiles.MaxSizeBytes)
        {
            throw new ContentUploadRejectedException(ContentUploadRejection.TooLarge);
        }

        _hash.AppendData(buffer.Span[..read]);
        return read;
    }

    /// <summary>
    /// Reads and checks the leading bytes now (OB-61), before the stream is handed to storage: an empty body or a
    /// signature that does not match throws <see cref="ContentUploadRejectedException"/>, and a failed or abandoned read
    /// throws as usual. The bytes are kept and returned by the first reads afterwards. Does nothing once checked.
    /// </summary>
    public Task CheckSignatureAsync(CancellationToken cancellationToken = default) =>
        _headerChecked ? Task.CompletedTask : CheckHeaderAsync(cancellationToken);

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

    private async Task CheckHeaderAsync(CancellationToken cancellationToken)
    {
        var header = new byte[ContentAssetFiles.SignatureLength];
        var filled = 0;
        while (filled < header.Length)
        {
            var read = await inner.ReadAsync(header.AsMemory(filled), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            filled += read;
        }

        _headerChecked = true;
        if (filled == 0)
        {
            throw new ContentUploadRejectedException(ContentUploadRejection.Empty);
        }

        if (ContentAssetFiles.KindFromSignature(header.AsSpan(0, filled)) != expected)
        {
            throw new ContentUploadRejectedException(ContentUploadRejection.TypeMismatch);
        }

        _pendingHeader = header[..filled];
    }

    private void Complete()
    {
        _completed = true;
        if (Length64 == 0)
        {
            throw new ContentUploadRejectedException(ContentUploadRejection.Empty);
        }

        _sha256 = _hash.GetHashAndReset();
    }
}
