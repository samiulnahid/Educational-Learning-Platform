using LearningPlatform.Application.Common.Storage;
using LearningPlatform.Application.Content.Assets.Objects;
using LearningPlatform.UnitTests.TestSupport;

namespace LearningPlatform.UnitTests.Application.Content;

/// <summary>OB-61 (owner decision 2026-12-10): the limits of one hourly cleanup run.</summary>
public sealed class AssetObjectCleanupSettingsTests
{
    [Fact]
    public void Defaults_AreTheApprovedConservativeLimits_AndAreConsistent()
    {
        var settings = new AssetObjectCleanupSettings();
        settings.Validate();

        Assert.Equal(10, settings.BatchSize);
        Assert.Equal(1, settings.MaxBatchesPerRun);
        Assert.Equal(TimeSpan.FromSeconds(10), settings.CheckTimeout);
        Assert.Equal(TimeSpan.FromSeconds(10), settings.ClaimTimeout);
        Assert.Equal(TimeSpan.FromSeconds(10), settings.DeleteTimeout);
        Assert.Equal(TimeSpan.FromSeconds(5), settings.CompletionTimeout);
        Assert.Equal(TimeSpan.FromSeconds(180), settings.RunDeadline);
        Assert.Equal(TimeSpan.FromMinutes(15), AssetObjectCleanupSettings.ClaimLease);
    }

    [Fact]
    public void WorstCase_ABatchTakes160Seconds_AndARun170_WithinTheDeadlineLeaseAndInvisibilityTimeout()
    {
        var settings = new AssetObjectCleanupSettings();

        Assert.Equal(TimeSpan.FromSeconds(160), settings.WorstCaseBatch); // 10 + 10 × (10 + 5)
        var run = settings.CheckTimeout + (settings.MaxBatchesPerRun * settings.WorstCaseBatch);
        Assert.Equal(TimeSpan.FromSeconds(170), run);
        Assert.True(run <= settings.RunDeadline);
        Assert.True(settings.RunDeadline * 5 <= AssetObjectCleanupSettings.ClaimLease);
        Assert.True(settings.RunDeadline * 5 <= AssetObjectCleanupSettings.InvisibilityTimeout);
    }

    [Fact]
    public void Throughput_IsAtMost10RowsAnHour_240ADay_So120OrphansADayAreFullyRemoved()
    {
        var settings = new AssetObjectCleanupSettings();
        var rowsPerDay = settings.BatchSize * settings.MaxBatchesPerRun * 24; // hourly runs
        Assert.Equal(240, rowsPerDay);
        Assert.Equal(120, rowsPerDay / 2); // each orphan takes two passes: the delete, then the purge after 24 hours
    }

    public static TheoryData<string, AssetObjectCleanupSettings> Inconsistent => new()
    {
        { "batch above the database limit", new AssetObjectCleanupSettings { BatchSize = 11 } },
        { "empty batch", new AssetObjectCleanupSettings { BatchSize = 0 } },
        { "a second batch exceeds the deadline", new AssetObjectCleanupSettings { MaxBatchesPerRun = 2 } },
        { "no batch", new AssetObjectCleanupSettings { MaxBatchesPerRun = 0 } },
        { "a slower delete exceeds the deadline", new AssetObjectCleanupSettings { DeleteTimeout = TimeSpan.FromSeconds(12) } },
        { "a deadline beyond the lease margin", new AssetObjectCleanupSettings { RunDeadline = TimeSpan.FromMinutes(4) } },
        { "a zero timeout", new AssetObjectCleanupSettings { CompletionTimeout = TimeSpan.Zero } },
    };

    [Theory]
    [MemberData(nameof(Inconsistent))]
    public void Validate_RefusesInconsistentLimits(string name, AssetObjectCleanupSettings settings)
    {
        Assert.NotNull(name);
        Assert.Throws<InvalidOperationException>(settings.Validate);
    }
}

public sealed class CleanUpAssetObjectsHandlerTests
{
    private readonly FakeObjects _objects = new();
    private readonly FakeFiles _files = new();
    private readonly ManualTimeProvider _time = new();

    public CleanUpAssetObjectsHandlerTests() => _objects.Clock = _time;

    [Fact]
    public async Task Run_DeletesEachClaimedObject_KeepsATombstone_OrRemovesTheRowAfterTheSecondDelete()
    {
        _objects.Due.AddRange([Row("a"), Row("b"), Row("c", purge: true)]);

        var result = await Handler().RunOnceAsync();

        Assert.Equal(new AssetObjectCleanupResult(0, 3, 2, 1, 0, 0), result);
        Assert.Equal(["a", "b", "c"], _files.Deleted);
        Assert.Equal(["delete a", "delete b", "purge c"], _objects.Completed);
        Assert.Equal([10], _objects.ClaimLimits);
    }

    [Fact]
    public async Task Run_ChecksConsistencyFirst_AndReportsTheQuarantinedCount()
    {
        _objects.Inconsistent = 2;

        var result = await Handler().RunOnceAsync();

        Assert.Equal(2, result.Quarantined);
        Assert.Equal(["check", "claim"], _objects.Calls);
    }

    [Fact]
    public async Task Run_ClaimsOneBatchOnly_EvenWhenItIsFull()
    {
        _objects.Due.AddRange(Enumerable.Range(0, 25).Select(i => Row($"k{i}")));

        var result = await Handler().RunOnceAsync();

        Assert.Equal(10, result.Claimed);
        Assert.Single(_objects.ClaimLimits);
        Assert.Equal(15, _objects.Due.Count);
    }

    public static TheoryData<Exception, string> DeleteFailures => new()
    {
        { new FileStoreUnavailableException("down"), "storage_unavailable" },
        { new FileStoreConflictException("other"), "storage_unavailable" },
        { new IOException("io"), "io" },
        { new UnauthorizedAccessException("denied"), "access_denied" },
    };

    [Theory]
    [MemberData(nameof(DeleteFailures))]
    public async Task Run_AFailedDelete_IsRecordedWithAFixedCode_AndTheRunGoesOn(Exception failure, string code)
    {
        _objects.Due.AddRange([Row("bad"), Row("good")]);
        _files.Failures["bad"] = failure;

        var result = await Handler().RunOnceAsync();

        Assert.Equal(new AssetObjectCleanupResult(0, 2, 1, 0, 1, 0), result);
        Assert.Equal([("bad", code)], _objects.Failures);
        Assert.Equal(["delete good"], _objects.Completed);
    }

    [Fact]
    public async Task Run_ADeleteThatNeverEnds_IsCutAtItsTimeout_AndRecordedAsTimeout()
    {
        _objects.Due.AddRange([Row("stuck"), Row("good")]);
        _files.Stall.Add("stuck");
        var settings = new AssetObjectCleanupSettings { DeleteTimeout = TimeSpan.FromMilliseconds(100) };

        var result = await new CleanUpAssetObjectsHandler(_objects, _files, settings, TimeProvider.System).RunOnceAsync()
            .WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(1, result.Failed);
        Assert.Equal([("stuck", "timeout")], _objects.Failures);
        Assert.Equal(["delete good"], _objects.Completed);
    }

    [Fact]
    public async Task Run_ALostClaim_IsCounted_NotCompleted()
    {
        _objects.Due.Add(Row("a"));
        _objects.LoseClaims = true;

        var result = await Handler().RunOnceAsync();

        Assert.Equal(new AssetObjectCleanupResult(0, 1, 0, 0, 0, 1), result);
    }

    [Fact]
    public async Task Run_NeverStartsABatch_WhenTheTimeLeftCannotCoverAWorstCaseBatch()
    {
        _objects.Due.Add(Row("a"));
        _objects.CheckTakes = TimeSpan.FromSeconds(21); // 180 − 21 = 159 s left < 160 s worst case

        var result = await Handler().RunOnceAsync();

        Assert.Equal(0, result.Claimed);
        Assert.Equal(["check"], _objects.Calls);
        Assert.Empty(_files.Deleted);
    }

    [Fact]
    public async Task Run_StartsTheBatch_WhenExactlyAWorstCaseBatchIsLeft()
    {
        _objects.Due.Add(Row("a"));
        _objects.CheckTakes = TimeSpan.FromSeconds(20);

        var result = await Handler().RunOnceAsync();

        Assert.Equal(1, result.Claimed);
    }

    [Fact]
    public async Task Run_ADatabaseFailure_EndsTheRun_AndNothingIsDeleted()
    {
        _objects.Due.Add(Row("a"));
        _objects.ClaimFailure = new InvalidOperationException("database down");

        await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().RunOnceAsync());

        Assert.Empty(_files.Deleted);
    }

    [Fact]
    public async Task Run_ACompletionFailure_EndsTheRun_FailClosed()
    {
        _objects.Due.AddRange([Row("a"), Row("b")]);
        _objects.CompletionFailure = new InvalidOperationException("database down");

        await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().RunOnceAsync());

        Assert.Equal(["a"], _files.Deleted); // the claim of "b" recovers through its lease
    }

    [Fact]
    public async Task Run_TheCallersCancellation_Propagates_AndIsNotRecordedAsAFailure()
    {
        _objects.Due.Add(Row("a"));
        using var caller = new CancellationTokenSource();
        _files.OnDelete = () => caller.Cancel();
        _files.Stall.Add("a");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Handler().RunOnceAsync(caller.Token));

        Assert.Empty(_objects.Failures);
    }

    [Fact]
    public async Task Run_InconsistentSettings_AreRefusedBeforeAnyDatabaseCall()
    {
        var handler = new CleanUpAssetObjectsHandler(_objects, _files, new AssetObjectCleanupSettings { BatchSize = 50 }, _time);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.RunOnceAsync());

        Assert.Empty(_objects.Calls);
    }

    private CleanUpAssetObjectsHandler Handler() => new(_objects, _files, new AssetObjectCleanupSettings(), _time);

    private static ClaimedAssetObject Row(string key, bool purge = false) => new(key, Guid.NewGuid(), purge);

    private sealed class FakeObjects : IAssetObjectCleanupStore
    {
        public List<ClaimedAssetObject> Due { get; } = [];

        public List<string> Calls { get; } = [];

        public List<int> ClaimLimits { get; } = [];

        public List<string> Completed { get; } = [];

        public List<(string Key, string Code)> Failures { get; } = [];

        public int Inconsistent { get; set; }

        public TimeSpan CheckTakes { get; set; }

        public bool LoseClaims { get; set; }

        public Exception? ClaimFailure { get; set; }

        public Exception? CompletionFailure { get; set; }

        public ManualTimeProvider? Clock { get; set; }

        public Task<int> QuarantineInconsistentAsync(CancellationToken cancellationToken = default)
        {
            Calls.Add("check");
            Clock?.Advance(CheckTakes);
            return Task.FromResult(Inconsistent);
        }

        public Task<IReadOnlyList<ClaimedAssetObject>> ClaimAsync(int limit, CancellationToken cancellationToken = default)
        {
            Calls.Add("claim");
            ClaimLimits.Add(limit);
            if (ClaimFailure is not null)
            {
                throw ClaimFailure;
            }

            var rows = Due.Take(limit).ToList();
            Due.RemoveRange(0, rows.Count);
            return Task.FromResult<IReadOnlyList<ClaimedAssetObject>>(rows);
        }

        public Task<bool> CompleteDeleteAsync(ClaimedAssetObject claimed, CancellationToken cancellationToken = default) => Complete($"delete {claimed.StorageKey}");

        public Task<bool> CompletePurgeAsync(ClaimedAssetObject claimed, CancellationToken cancellationToken = default) => Complete($"purge {claimed.StorageKey}");

        public Task<bool> RecordFailureAsync(ClaimedAssetObject claimed, string errorCode, CancellationToken cancellationToken = default)
        {
            Failures.Add((claimed.StorageKey, errorCode));
            return Task.FromResult(true);
        }

        private Task<bool> Complete(string what)
        {
            if (CompletionFailure is not null)
            {
                throw CompletionFailure;
            }

            if (LoseClaims)
            {
                return Task.FromResult(false);
            }

            Completed.Add(what);
            return Task.FromResult(true);
        }
    }

    private sealed class FakeFiles : IFileStore
    {
        public List<string> Deleted { get; } = [];

        public Dictionary<string, Exception> Failures { get; } = [];

        public HashSet<string> Stall { get; } = [];

        public Action? OnDelete { get; set; }

        public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            OnDelete?.Invoke();
            if (Stall.Contains(key))
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            if (Failures.TryGetValue(key, out var failure))
            {
                throw failure;
            }

            Deleted.Add(key);
        }

        public Task WriteAsync(string key, Stream content, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
