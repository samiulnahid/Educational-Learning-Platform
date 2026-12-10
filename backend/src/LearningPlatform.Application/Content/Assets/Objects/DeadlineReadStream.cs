namespace LearningPlatform.Application.Content.Assets.Objects;

/// <summary>A stage of a content operation ran out of time (OB-61): the read was abandoned and the operation fails.</summary>
public sealed class ContentStageTimeoutException() : TimeoutException("A content operation stage exceeded its time limit.");

/// <summary>
/// A forward-only view of <paramref name="inner"/> whose reads end at the stage token (OB-61): each read gets the
/// stage token too, and a read that does not honour it is ABANDONED when the stage ends (the caller then disposes the
/// inner stream, which releases it). After the stage ended every read throws <see cref="ContentStageTimeoutException"/>;
/// the caller's own cancellation stays an <see cref="OperationCanceledException"/>. The inner stream is not disposed here.
/// </summary>
public sealed class DeadlineReadStream(Stream inner, CancellationToken stage) : Stream
{
    private bool _expired;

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
        cancellationToken.ThrowIfCancellationRequested();
        if (_expired || stage.IsCancellationRequested)
        {
            _expired = true;
            throw new ContentStageTimeoutException();
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stage);
        var read = inner.ReadAsync(buffer, linked.Token).AsTask();
        try
        {
            return await read.WaitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && stage.IsCancellationRequested)
        {
            _expired = true;
            Observe(read);
            throw new ContentStageTimeoutException();
        }
        catch (OperationCanceledException)
        {
            Observe(read);
            throw;
        }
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

    /// <summary>An abandoned read ends later (when the inner stream is disposed); its failure is expected and observed here.</summary>
    private static void Observe(Task<int> read) =>
        _ = read.ContinueWith(static task => _ = task.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
}
