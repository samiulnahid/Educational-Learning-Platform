using LearningPlatform.Application.Common.Storage;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Content.Assets;
using LearningPlatform.Application.Content.Assets.Objects;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.UnitTests.Application.Content;

/// <summary>
/// OB-61 review fix M1: the storage-write boundary is the call of <see cref="IFileStore.WriteAsync"/>. A refusal
/// before it retires the reservation (the store was never called); nothing that happens from the call on retires it.
/// </summary>
public sealed class ContentUploadWriteTests
{
    private const string Key = "content/assets/key";
    private static readonly byte[] Pdf = "%PDF-1.7\nbody of the file"u8.ToArray();

    // ------------------------------------------------------------------ before the boundary: retired, store never called

    [Fact]
    public async Task WriteAsync_EmptyBody_RetiresAndNeverCallsTheStore()
    {
        var (store, objects) = (new FakeStore(), new FakeObjects());

        var error = await Write(store, objects, new MemoryStream());

        Assert.Equal(ContentErrors.AssetInvalidUpload, error);
        AssertRetiredBeforeTheStore(store, objects);
    }

    [Fact]
    public async Task WriteAsync_WrongSignature_RetiresAndNeverCallsTheStore()
    {
        var (store, objects) = (new FakeStore(), new FakeObjects());
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0, 1, 2, 3];

        var error = await Write(store, objects, new MemoryStream(png));

        Assert.Equal(ContentErrors.AssetUnsupportedType, error);
        AssertRetiredBeforeTheStore(store, objects);
    }

    [Fact]
    public async Task WriteAsync_ShortBodyWithTheWrongSignature_RetiresAndNeverCallsTheStore()
    {
        var (store, objects) = (new FakeStore(), new FakeObjects());

        var error = await Write(store, objects, new MemoryStream("%PD"u8.ToArray()));

        Assert.Equal(ContentErrors.AssetUnsupportedType, error);
        AssertRetiredBeforeTheStore(store, objects);
    }

    [Fact]
    public async Task WriteAsync_BodyReadFailsDuringTheSignatureCheck_RetiresAndNeverCallsTheStore()
    {
        var (store, objects) = (new FakeStore(), new FakeObjects());

        var error = await Write(store, objects, new FailingStream(prefix: [], new IOException("the client went away")));

        Assert.Equal(ContentErrors.AssetInvalidUpload, error);
        AssertRetiredBeforeTheStore(store, objects);
    }

    [Fact]
    public async Task WriteAsync_BodyStageEndedDuringTheSignatureCheck_RetiresAndNeverCallsTheStore()
    {
        var (store, objects) = (new FakeStore(), new FakeObjects());
        using var stage = new CancellationTokenSource();
        await stage.CancelAsync();

        var error = await Write(store, objects, new DeadlineReadStream(new MemoryStream(Pdf), stage.Token));

        Assert.Equal(ContentErrors.AssetInvalidUpload, error);
        AssertRetiredBeforeTheStore(store, objects);
    }

    [Fact]
    public async Task WriteAsync_CancelledDuringTheSignatureCheck_RetiresRethrowsAndNeverCallsTheStore()
    {
        var (store, objects) = (new FakeStore(), new FakeObjects());
        using var caller = new CancellationTokenSource();
        await caller.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Write(store, objects, new MemoryStream(Pdf), caller.Token));

        AssertRetiredBeforeTheStore(store, objects);
    }

    // ------------------------------------------------------------------ from the boundary on: never retired

    [Fact]
    public async Task WriteAsync_Stored_ReturnsNullAndNeitherRetiresNorQuarantines()
    {
        var (store, objects) = (new FakeStore(), new FakeObjects());

        var error = await Write(store, objects, new MemoryStream(Pdf));

        Assert.Null(error);
        Assert.Equal(Pdf, store.Received);
        AssertUntouched(store, objects);
    }

    [Fact]
    public async Task WriteAsync_OversizedBodyFoundByTheStoresRead_IsTooLargeAndNotRetired()
    {
        var (store, objects) = (new FakeStore(), new FakeObjects());

        var error = await Write(store, objects, new EndlessPdfStream());

        Assert.Equal(ContentErrors.AssetTooLarge, error);
        AssertUntouched(store, objects);
    }

    [Fact]
    public async Task WriteAsync_BodyReadFailsAfterTheStoreWasCalled_IsInvalidAndNotRetired()
    {
        var (store, objects) = (new FakeStore(), new FakeObjects());

        var error = await Write(store, objects, new FailingStream(Pdf, new IOException("truncated")));

        Assert.Equal(ContentErrors.AssetInvalidUpload, error);
        AssertUntouched(store, objects);
    }

    [Fact]
    public async Task WriteAsync_BodyStageEndedAfterTheStoreWasCalled_IsInvalidAndNotRetired()
    {
        var (store, objects) = (new FakeStore(), new FakeObjects());
        using var stage = new CancellationTokenSource();
        store.OnWrite = () => stage.Cancel(); // the stage ends once the store has the stream

        var error = await Write(store, objects, new DeadlineReadStream(new MemoryStream(Pdf), stage.Token));

        Assert.Equal(ContentErrors.AssetInvalidUpload, error);
        AssertUntouched(store, objects);
    }

    [Fact]
    public async Task WriteAsync_StorageUnavailable_IsUnavailableAndNotRetired()
    {
        var (store, objects) = (new FakeStore { Throws = new FileStoreUnavailableException("down") }, new FakeObjects());

        var error = await Write(store, objects, new MemoryStream(Pdf));

        Assert.Equal(ContentErrors.AssetStorageUnavailable, error);
        AssertUntouched(store, objects);
    }

    [Fact]
    public async Task WriteAsync_CancelledAfterTheStoreWasCalled_RethrowsAndIsNotRetired()
    {
        var (store, objects) = (new FakeStore { Throws = new OperationCanceledException() }, new FakeObjects());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Write(store, objects, new MemoryStream(Pdf)));

        AssertUntouched(store, objects);
    }

    [Fact]
    public async Task WriteAsync_UnexpectedStoreFailure_PropagatesAndIsNotRetired()
    {
        var (store, objects) = (new FakeStore { Throws = new InvalidOperationException("unknown outcome") }, new FakeObjects());

        await Assert.ThrowsAsync<InvalidOperationException>(() => Write(store, objects, new MemoryStream(Pdf)));

        AssertUntouched(store, objects);
    }

    [Fact]
    public async Task WriteAsync_DifferentContentUnderTheKey_QuarantinesAndNeverRetires()
    {
        var (store, objects) = (new FakeStore { Throws = new FileStoreConflictException("different") }, new FakeObjects());

        var error = await Write(store, objects, new MemoryStream(Pdf));

        Assert.Equal(ContentErrors.AssetStorageUnavailable, error);
        Assert.True(store.Called);
        Assert.Empty(objects.Retired);
        Assert.Equal([Key], objects.Quarantined);
    }

    [Fact]
    public async Task CheckSignatureAsync_KeepsTheLeadingBytes_SoTheStoreReceivesTheWholeUpload()
    {
        await using var upload = new ContentUploadStream(new MemoryStream(Pdf), ContentAssetKind.Pdf);

        await upload.CheckSignatureAsync();
        await upload.CheckSignatureAsync(); // checked once
        var copy = new MemoryStream();
        await upload.CopyToAsync(copy);

        Assert.Equal(Pdf, copy.ToArray());
        Assert.Equal(Pdf.Length, upload.Length64);
    }

    private static async Task<LearningPlatform.Application.Common.Results.Error?> Write(
        FakeStore store, FakeObjects objects, Stream body, CancellationToken cancellationToken = default)
    {
        await using var upload = new ContentUploadStream(body, ContentAssetKind.Pdf);
        return await ContentUploadWrite.WriteAsync(store, objects, Key, upload, cancellationToken);
    }

    private static void AssertRetiredBeforeTheStore(FakeStore store, FakeObjects objects)
    {
        Assert.False(store.Called);
        Assert.Equal([Key], objects.Retired);
        Assert.Empty(objects.Quarantined);
    }

    private static void AssertUntouched(FakeStore store, FakeObjects objects)
    {
        Assert.True(store.Called);
        Assert.Empty(objects.Retired);
        Assert.Empty(objects.Quarantined);
    }

    /// <summary>Reads the whole stream like a real store (unless told to throw first).</summary>
    private sealed class FakeStore : IFileStore
    {
        public bool Called { get; private set; }

        public Exception? Throws { get; init; }

        public Action? OnWrite { get; set; }

        public byte[]? Received { get; private set; }

        public async Task WriteAsync(string key, Stream content, CancellationToken cancellationToken = default)
        {
            Called = true;
            OnWrite?.Invoke();
            if (Throws is not null)
            {
                throw Throws;
            }

            var copy = new MemoryStream();
            await content.CopyToAsync(copy, cancellationToken);
            Received = copy.ToArray();
        }

        public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task DeleteAsync(string key, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeObjects : IContentAssetObjects
    {
        public List<string> Retired { get; } = [];

        public List<string> Quarantined { get; } = [];

        public Task ReserveAsync(string storageKey, TimeSpan lifetime, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<bool> TryQuarantineAsync(string storageKey)
        {
            Quarantined.Add(storageKey);
            return Task.FromResult(true);
        }

        public Task<bool> TryRetireUnwrittenAsync(string storageKey)
        {
            Retired.Add(storageKey);
            return Task.FromResult(true);
        }

        public Task<bool> TryCompleteReleaseAsync(string storageKey) => Task.FromResult(true);
    }

    /// <summary>Returns <c>prefix</c>, then every read throws <c>failure</c>.</summary>
    private sealed class FailingStream(byte[] prefix, Exception failure) : ReadOnlyStream
    {
        private int _offset;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_offset >= prefix.Length)
            {
                throw failure;
            }

            var read = Math.Min(buffer.Length, prefix.Length - _offset);
            prefix.AsSpan(_offset, read).CopyTo(buffer.Span);
            _offset += read;
            return ValueTask.FromResult(read);
        }
    }

    /// <summary>A PDF signature followed by zeros, without end (never held in memory).</summary>
    private sealed class EndlessPdfStream : ReadOnlyStream
    {
        private bool _headerSent;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (!_headerSent)
            {
                _headerSent = true;
                var read = Math.Min(buffer.Length, Pdf.Length);
                Pdf.AsSpan(0, read).CopyTo(buffer.Span);
                return ValueTask.FromResult(read);
            }

            buffer.Span.Clear();
            return ValueTask.FromResult(buffer.Length);
        }
    }

    private abstract class ReadOnlyStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
