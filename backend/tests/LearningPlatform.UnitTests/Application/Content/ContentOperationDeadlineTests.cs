using LearningPlatform.Application.Content.Assets;
using LearningPlatform.Application.Content.Assets.Objects;
using LearningPlatform.UnitTests.TestSupport;

namespace LearningPlatform.UnitTests.Application.Content;

/// <summary>OB-61 (owner decision 2026-12-10): the enforced budgets of an upload and a version copy.</summary>
public sealed class ContentOperationBudgetTests
{
    [Fact]
    public void Validate_TheApprovedBudget_IsConsistent()
    {
        ContentOperationBudget.Validate();
    }

    [Fact]
    public void Upload_Is45Minutes_AndItsStagesFitWithSlack()
    {
        Assert.Equal(TimeSpan.FromMinutes(45), ContentOperationBudget.Upload);
        Assert.Equal(TimeSpan.FromSeconds((40 * 60) + 15), ContentOperationBudget.UploadStages); // 60 + 15 + 1800 + 360 + 60 + 120
        Assert.True(ContentOperationBudget.Upload - ContentOperationBudget.UploadStages >= TimeSpan.FromMinutes(4));
    }

    [Fact]
    public void Copy_Is3Hours30Minutes_AndTwentySequentialFilesFitWithSlack()
    {
        Assert.Equal(TimeSpan.FromMinutes(210), ContentOperationBudget.Copy);
        Assert.Equal(20, ContentAssetFiles.MaxPerVersion);
        Assert.Equal(TimeSpan.FromMinutes(198), ContentOperationBudget.CopyStages(ContentAssetFiles.MaxPerVersion)); // 60 + 20 × 585 + 120 s
        Assert.True(ContentOperationBudget.Copy - ContentOperationBudget.CopyStages(ContentAssetFiles.MaxPerVersion) >= TimeSpan.FromMinutes(12));
    }

    [Fact]
    public void EveryDeadline_FitsTheLongestReservationTheDatabaseAccepts()
    {
        Assert.Equal(TimeSpan.FromHours(4), ContentOperationBudget.MaxReservationLifetime);
        Assert.True(ContentOperationBudget.Upload <= ContentOperationBudget.MaxReservationLifetime);
        Assert.True(ContentOperationBudget.Copy <= ContentOperationBudget.MaxReservationLifetime);
    }

    [Fact]
    public void BodyAndSourceStages_AllowTheLargestFileAtTheDocumentedRates()
    {
        const double kib = 1024;
        // An upload body of the maximum size needs at most about 14.2 KiB/s; a copy source about 256 KiB/s with a margin.
        Assert.True(ContentAssetFiles.MaxSizeBytes / kib / ContentOperationBudget.UploadBody.TotalSeconds < 14.3);
        Assert.True(ContentAssetFiles.MaxSizeBytes / (256 * kib) <= ContentOperationBudget.CopySource.TotalSeconds * 2 / 3);
    }
}

public sealed class ContentOperationDeadlineTests
{
    [Fact]
    public void Remaining_CountsDown_AndIsNeverNegative()
    {
        var time = new ManualTimeProvider();
        using var operation = new ContentOperationDeadline(TimeSpan.FromMinutes(45), time, CancellationToken.None);

        Assert.Equal(TimeSpan.FromMinutes(45), operation.Remaining);
        time.Advance(TimeSpan.FromMinutes(44));
        Assert.Equal(TimeSpan.FromMinutes(1), operation.Remaining);
        time.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(TimeSpan.Zero, operation.Remaining);
    }

    [Fact]
    public void Token_IsCancelledAtTheDeadline_NotBefore()
    {
        var time = new ManualTimeProvider();
        using var operation = new ContentOperationDeadline(TimeSpan.FromMinutes(45), time, CancellationToken.None);

        time.Advance(TimeSpan.FromMinutes(45) - TimeSpan.FromTicks(1));
        Assert.False(operation.Token.IsCancellationRequested);
        time.Advance(TimeSpan.FromTicks(1));
        Assert.True(operation.Token.IsCancellationRequested);
    }

    [Fact]
    public void Stage_EndsAtItsOwnLimit_WithoutEndingTheOperation()
    {
        var time = new ManualTimeProvider();
        using var operation = new ContentOperationDeadline(TimeSpan.FromMinutes(45), time, CancellationToken.None);
        using var stage = operation.Stage(TimeSpan.FromSeconds(60));

        time.Advance(TimeSpan.FromSeconds(60));

        Assert.True(stage.Token.IsCancellationRequested);
        Assert.False(operation.Token.IsCancellationRequested);
    }

    [Fact]
    public void Stage_EndsAtTheDeadline_WhenTheDeadlineComesFirst()
    {
        var time = new ManualTimeProvider();
        using var operation = new ContentOperationDeadline(TimeSpan.FromSeconds(30), time, CancellationToken.None);
        using var stage = operation.Stage(TimeSpan.FromMinutes(30));

        time.Advance(TimeSpan.FromSeconds(30));

        Assert.True(stage.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task CallerCancellation_EndsTheOperationAndItsStages_AndTheCallerTokenIsKept()
    {
        using var caller = new CancellationTokenSource();
        using var operation = new ContentOperationDeadline(TimeSpan.FromMinutes(45), new ManualTimeProvider(), caller.Token);
        using var stage = operation.Stage(TimeSpan.FromSeconds(60));

        await caller.CancelAsync();

        Assert.True(operation.Token.IsCancellationRequested);
        Assert.True(stage.Token.IsCancellationRequested);
        Assert.Equal(caller.Token, operation.CallerToken);
    }

    [Fact]
    public void ANonPositiveBudgetOrStage_IsRefused()
    {
        var time = new ManualTimeProvider();
        Assert.Throws<ArgumentOutOfRangeException>(() => new ContentOperationDeadline(TimeSpan.Zero, time, CancellationToken.None));
        using var operation = new ContentOperationDeadline(TimeSpan.FromMinutes(1), time, CancellationToken.None);
        Assert.Throws<ArgumentOutOfRangeException>(() => operation.Stage(TimeSpan.Zero));
    }

    [Fact]
    public async Task ReserveWithin_UsesTheTimeLeftAsTheLifetime_AndRefusesWhenNoTimeIsLeft()
    {
        var time = new ManualTimeProvider();
        var objects = new RecordingObjects();
        using var operation = new ContentOperationDeadline(TimeSpan.FromMinutes(45), time, CancellationToken.None);

        time.Advance(TimeSpan.FromMinutes(10));
        await objects.ReserveWithinAsync("content-assets/a", operation);
        Assert.Equal(("content-assets/a", TimeSpan.FromMinutes(35)), Assert.Single(objects.Reserved));

        time.Advance(TimeSpan.FromMinutes(35));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => objects.ReserveWithinAsync("content-assets/b", operation));
        Assert.Single(objects.Reserved);
    }

    private sealed class RecordingObjects : IContentAssetObjects
    {
        public List<(string Key, TimeSpan Lifetime)> Reserved { get; } = [];

        public Task ReserveAsync(string storageKey, TimeSpan lifetime, CancellationToken cancellationToken = default)
        {
            Reserved.Add((storageKey, lifetime));
            return Task.CompletedTask;
        }

        public Task<bool> TryQuarantineAsync(string storageKey) => Task.FromResult(true);

        public Task<bool> TryRetireUnwrittenAsync(string storageKey) => Task.FromResult(true);

        public Task<bool> TryCompleteReleaseAsync(string storageKey) => Task.FromResult(true);
    }
}

public sealed class DeadlineReadStreamTests
{
    [Fact]
    public async Task Reads_ArePassedThrough_AndTheInnerStreamIsNotDisposed()
    {
        var inner = new MemoryStream([1, 2, 3]);
        using var stage = new CancellationTokenSource();
        await using (var stream = new DeadlineReadStream(inner, stage.Token))
        {
            var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            Assert.Equal([1, 2, 3], copy.ToArray());
        }

        Assert.True(inner.CanRead);
    }

    [Fact]
    public async Task AReadThatIgnoresCancellation_IsAbandonedWhenTheStageEnds_AsAStageTimeout()
    {
        var inner = new StalledStream();
        using var stage = new CancellationTokenSource();
        await using var stream = new DeadlineReadStream(inner, stage.Token);

        var read = stream.ReadAsync(new byte[16]).AsTask();
        await inner.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await stage.CancelAsync();

        await Assert.ThrowsAsync<ContentStageTimeoutException>(() => read.WaitAsync(TimeSpan.FromSeconds(10)));
        await Assert.ThrowsAsync<ContentStageTimeoutException>(() => stream.ReadAsync(new byte[16]).AsTask()); // stays expired
        inner.Release(); // the abandoned read ends later; its outcome is observed, never surfaced
    }

    [Fact]
    public async Task TheCallersCancellation_StaysACancellation()
    {
        var inner = new StalledStream();
        using var stage = new CancellationTokenSource();
        using var caller = new CancellationTokenSource();
        await using var stream = new DeadlineReadStream(inner, stage.Token);

        var read = stream.ReadAsync(new byte[16], caller.Token).AsTask();
        await inner.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await caller.CancelAsync();

        var cancelled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.IsNotType<ContentStageTimeoutException>(cancelled);
        inner.Release();
    }

    [Fact]
    public async Task AfterTheStageEnded_NoReadReachesTheInnerStream()
    {
        var inner = new MemoryStream([1, 2, 3]);
        using var stage = new CancellationTokenSource();
        await stage.CancelAsync();
        await using var stream = new DeadlineReadStream(inner, stage.Token);

        await Assert.ThrowsAsync<ContentStageTimeoutException>(() => stream.ReadAsync(new byte[16]).AsTask());
        Assert.Equal(0, inner.Position);
    }

    [Fact]
    public void SynchronousReads_AreNotSupported()
    {
        using var stage = new CancellationTokenSource();
        using var stream = new DeadlineReadStream(new MemoryStream([1]), stage.Token);
        Assert.Throws<NotSupportedException>(() => stream.Read(new byte[1], 0, 1));
    }

    /// <summary>A stream whose reads never honour cancellation: they end only when released, with an IOException.</summary>
    private sealed class StalledStream : Stream
    {
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public void Release() => _release.TrySetResult();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Started.TrySetResult();
            await _release.Task; // deliberately ignores the token
            throw new IOException("released");
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
