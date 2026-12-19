using LearningPlatform.Application.Content.Videos;
using LearningPlatform.Application.Content.Videos.StatusSync;
using LearningPlatform.Domain.Content;
using LearningPlatform.UnitTests.TestSupport;

namespace LearningPlatform.UnitTests.Application.Content;

/// <summary>L3.2a B2: the limits of a video status synchronization run (owner decision D3).</summary>
public sealed class VideoStatusSyncSettingsTests
{
    [Fact]
    public void Defaults_AreValid_AndAreTheApprovedLimits()
    {
        var settings = new VideoStatusSyncSettings();

        settings.Validate();

        Assert.Equal(10, settings.BatchSize);
        Assert.Equal(TimeSpan.FromSeconds(5), settings.ProviderTimeout);
        Assert.Equal(TimeSpan.FromSeconds(40), settings.RunDeadline);
        Assert.True(VideoStatusSyncSettings.ClaimLease >= 5 * settings.RunDeadline);
        Assert.Equal(3, VideoStatusSyncSettings.MassMissingMinimum);
    }

    public static TheoryData<string, VideoStatusSyncSettings> Invalid => new()
    {
        { "a provider call over 5 seconds (D3)", new VideoStatusSyncSettings { ProviderTimeout = TimeSpan.FromSeconds(6) } },
        { "a run over 40 seconds (D3)", new VideoStatusSyncSettings { RunDeadline = TimeSpan.FromSeconds(41) } },
        { "no video", new VideoStatusSyncSettings { BatchSize = 0 } },
        { "more than 10 videos (A11)", new VideoStatusSyncSettings { BatchSize = 11 } },
        { "a zero timeout", new VideoStatusSyncSettings { RecordTimeout = TimeSpan.Zero } },
        { "stages longer than the run", new VideoStatusSyncSettings { ClaimTimeout = TimeSpan.FromSeconds(34), RecordTimeout = TimeSpan.FromSeconds(2) } },
    };

    [Theory]
    [MemberData(nameof(Invalid))]
    public void Validate_RefusesLimitsOutsideTheDecision(string name, VideoStatusSyncSettings settings)
    {
        Assert.False(string.IsNullOrEmpty(name));
        Assert.Throws<InvalidOperationException>(settings.Validate);
    }
}

/// <summary>
/// L3.2a B2: one video status synchronization run without a database or a provider: the shared mapping and the A11
/// grace, the mass-Missing safeguard (D2), the execution budget and the stop at the first transient failure (D3), the
/// run's identifiers (D4), lost claims and cancellation.
/// </summary>
public sealed class SyncVideoStatusesHandlerTests
{
    private static readonly VideoStatusSyncRun Run = new("0123456789abcdef0123456789abcdef", "fedcba9876543210fedcba9876543210");

    private readonly ManualTimeProvider _time = new();
    private readonly FakeStore _store = new();
    private readonly FakeProvider _provider;

    public SyncVideoStatusesHandlerTests()
    {
        _provider = new FakeProvider(_time);
        _store.Clock = _time;
    }

    private DateTimeOffset Now => _time.GetUtcNow();

    [Fact]
    public async Task Run_ClaimsAtMostTen_AppliesTheSharedMapping_AndPassesTheRunIdentifiers()
    {
        var processing = Due(VideoStatus.AwaitingUpload);
        var ready = Due(VideoStatus.Processing);
        var failed = Due(VideoStatus.AwaitingUpload);
        var same = Due(VideoStatus.Processing);
        _provider.Answer(processing, new VideoProviderStatus(VideoProviderState.Processing, 4096));
        _provider.Answer(ready, new VideoProviderStatus(VideoProviderState.Ready, 4096, 600));
        _provider.Answer(failed, new VideoProviderStatus(VideoProviderState.Failed));
        _provider.Answer(same, new VideoProviderStatus(VideoProviderState.Processing, 4096));
        _store.Outcome = result => result.Change is null ? VideoCheckOutcome.Unchanged : VideoCheckOutcome.Changed;

        var result = await Handler().RunOnceAsync(Run);

        Assert.Equal([10], _store.ClaimLimits);
        Assert.Equal(new VideoStatusSyncResult(4, 4, 3, 1, 0, 0, 0, VideoStatusSyncStop.Completed, null), result);
        Assert.Equal(
            [
                new VideoStatusChange(processing.VideoId, VideoStatus.Processing, SizeBytes: 4096),
                new VideoStatusChange(ready.VideoId, VideoStatus.Ready, SizeBytes: 4096, DurationSeconds: 600),
                new VideoStatusChange(failed.VideoId, VideoStatus.Failed, Failure: VideoFailure.ProviderError),
                null,
            ],
            _store.Recorded.Select(recorded => recorded.Change));
        Assert.All(_store.Recorded, recorded => Assert.Equal((Run.CorrelationId, Run.TraceId), (recorded.CorrelationId, recorded.TraceId)));
        Assert.Equal(_store.Claimed.Select(claim => claim.ClaimId), _store.Recorded.Select(recorded => recorded.Claim.ClaimId));
    }

    [Fact]
    public async Task Run_NothingDue_AsksTheProviderNothing()
    {
        var result = await Handler().RunOnceAsync(Run);

        Assert.Equal(new VideoStatusSyncResult(0, 0, 0, 0, 0, 0, 0, VideoStatusSyncStop.Completed, null), result);
        Assert.Empty(_provider.Calls);
    }

    [Fact]
    public async Task Run_Missing_OnlyAfterTheUploadAddressExpiredPlusTheGrace()
    {
        var early = Due(VideoStatus.AwaitingUpload, expiresAgo: ContentVideoHandlers.MissingGrace - TimeSpan.FromSeconds(1));
        var late = Due(VideoStatus.AwaitingUpload, expiresAgo: ContentVideoHandlers.MissingGrace);
        _provider.Answer(early, new VideoProviderStatus(VideoProviderState.Missing));
        _provider.Answer(late, new VideoProviderStatus(VideoProviderState.Missing));

        var result = await Handler().RunOnceAsync(Run);

        Assert.Equal(0, result.MissingSuppressed);
        Assert.Equal([null, new VideoStatusChange(late.VideoId, VideoStatus.Failed, Failure: VideoFailure.Missing)], _store.Recorded.Select(recorded => recorded.Change));
    }

    [Fact]
    public async Task Run_MassMissing_SetsAsideEveryMissingReport_AndAppliesTheOtherResults()
    {
        var missing = Enumerable.Range(0, 3).Select(_ => Due(VideoStatus.AwaitingUpload)).ToArray();
        var ready = Due(VideoStatus.Processing);
        foreach (var claim in missing)
        {
            _provider.Answer(claim, new VideoProviderStatus(VideoProviderState.Missing));
        }

        _provider.Answer(ready, new VideoProviderStatus(VideoProviderState.Ready, 10, 20));

        var result = await Handler().RunOnceAsync(Run);

        Assert.True(result.MassMissing);
        Assert.Equal(3, result.MissingSuppressed);
        Assert.Equal([null, null, null, new VideoStatusChange(ready.VideoId, VideoStatus.Ready, SizeBytes: 10, DurationSeconds: 20)],
            _store.Recorded.Select(recorded => recorded.Change));
    }

    [Theory]
    [InlineData(2, 0)] // fewer than three Missing reports
    [InlineData(3, 3)] // three of six: not more than half
    public async Task Run_BelowTheMassMissingThreshold_AppliesTheMissingResults(int missingCount, int others)
    {
        for (var i = 0; i < missingCount; i++)
        {
            _provider.Answer(Due(VideoStatus.AwaitingUpload), new VideoProviderStatus(VideoProviderState.Missing));
        }

        for (var i = 0; i < others; i++)
        {
            _provider.Answer(Due(VideoStatus.Processing), new VideoProviderStatus(VideoProviderState.Processing, 10));
        }

        var result = await Handler().RunOnceAsync(Run);

        Assert.False(result.MassMissing);
        Assert.Equal(missingCount, _store.Recorded.Count(recorded => recorded.Change?.Failure == VideoFailure.Missing));
    }

    [Fact]
    public async Task Run_StopsAtTheFirstTransientFailure_RecordsTheEarlierAnswers_AndLeavesTheRestClaimed()
    {
        var first = Due(VideoStatus.Processing);
        var failing = Due(VideoStatus.Processing);
        var never = Due(VideoStatus.Processing);
        _provider.Answer(first, new VideoProviderStatus(VideoProviderState.Ready, 10, 20));
        _provider.Fail(failing, VideoProviderFailure.RateLimited);
        _provider.Answer(never, new VideoProviderStatus(VideoProviderState.Ready, 10, 20));

        var result = await Handler().RunOnceAsync(Run);

        Assert.Equal((VideoStatusSyncStop.ProviderFailure, VideoProviderFailure.RateLimited), (result.Stop, result.Failure));
        Assert.Equal((3, 1, 2), (result.Claimed, result.Answered, result.Unpolled));
        Assert.Equal([first.ProviderVideoId, failing.ProviderVideoId], _provider.Calls);
        Assert.Equal([first.VideoId], _store.Recorded.Select(recorded => recorded.Claim.VideoId));
    }

    [Fact]
    public async Task Run_AProviderCallOverFiveSeconds_IsATimeout_AndStopsPolling()
    {
        var slow = Due(VideoStatus.Processing);
        Due(VideoStatus.Processing);
        _provider.Hang(slow);

        var result = await Handler().RunOnceAsync(Run);

        Assert.Equal((VideoStatusSyncStop.ProviderFailure, VideoProviderFailure.Timeout), (result.Stop, result.Failure));
        Assert.Equal((0, 2), (result.Answered, result.Unpolled));
        Assert.Single(_provider.Calls);
        Assert.Empty(_store.Recorded);
    }

    [Fact]
    public async Task Run_StaysWithinTheFortySecondBudget_LeavingTimeToRecordEveryAnswer()
    {
        for (var i = 0; i < 10; i++)
        {
            _provider.Answer(Due(VideoStatus.Processing), new VideoProviderStatus(VideoProviderState.Processing, 10));
        }

        _provider.Takes = TimeSpan.FromSeconds(4.9);
        _store.RecordTakes = TimeSpan.FromSeconds(1.9);
        var started = Now;

        var result = await Handler().RunOnceAsync(Run);

        Assert.Equal(VideoStatusSyncStop.Budget, result.Stop);
        Assert.True(result.Answered is > 0 and < 10, $"answered {result.Answered}");
        Assert.Equal(10 - result.Answered, result.Unpolled);
        Assert.Equal(result.Answered, _store.Recorded.Count);
        Assert.True(Now - started <= TimeSpan.FromSeconds(40), $"the run took {Now - started}");
    }

    [Fact]
    public async Task Run_ALostClaim_IsCounted_AndChangesNothingElse()
    {
        _provider.Answer(Due(VideoStatus.Processing), new VideoProviderStatus(VideoProviderState.Ready, 10, 20));
        _store.Outcome = _ => VideoCheckOutcome.LostClaim;

        var result = await Handler().RunOnceAsync(Run);

        Assert.Equal((0, 0, 1), (result.Changed, result.Unchanged, result.LostClaims));
    }

    [Fact]
    public async Task Run_TheHostsCancellation_EndsTheRun_WithoutRecording()
    {
        var claim = Due(VideoStatus.Processing);
        using var host = new CancellationTokenSource();
        _provider.Answer(claim, new VideoProviderStatus(VideoProviderState.Ready, 10, 20));
        _provider.OnCall = host.Cancel;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Handler().RunOnceAsync(Run, host.Token));

        Assert.Empty(_store.Recorded);
    }

    private SyncVideoStatusesHandler Handler() => new(_store, _provider, new VideoStatusSyncSettings(), _time);

    private ClaimedVideoCheck Due(VideoStatus status, TimeSpan? expiresAgo = null)
    {
        var id = Guid.NewGuid();
        var claim = new ClaimedVideoCheck(id, Guid.NewGuid(), "p" + id.ToString("N"), status, Now - (expiresAgo ?? TimeSpan.FromHours(1)));
        _store.Due.Add(claim);
        return claim;
    }

    private sealed class FakeStore : IVideoStatusSyncStore
    {
        public List<ClaimedVideoCheck> Due { get; } = [];

        public List<ClaimedVideoCheck> Claimed { get; } = [];

        public List<int> ClaimLimits { get; } = [];

        public List<VideoCheckResult> Recorded { get; } = [];

        public Func<VideoCheckResult, VideoCheckOutcome> Outcome { get; set; } = _ => VideoCheckOutcome.Unchanged;

        public TimeSpan RecordTakes { get; set; }

        public ManualTimeProvider? Clock { get; set; }

        public Task<IReadOnlyList<ClaimedVideoCheck>> ClaimAsync(int limit, CancellationToken cancellationToken = default)
        {
            ClaimLimits.Add(limit);
            var claimed = Due.Take(limit).ToList();
            Due.RemoveRange(0, claimed.Count);
            Claimed.AddRange(claimed);
            return Task.FromResult<IReadOnlyList<ClaimedVideoCheck>>(claimed);
        }

        public Task<VideoCheckOutcome> RecordAsync(VideoCheckResult result, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (RecordTakes > TimeSpan.Zero)
            {
                Clock?.Advance(RecordTakes);
            }

            Recorded.Add(result);
            return Task.FromResult(Outcome(result));
        }
    }

    private sealed class FakeProvider(ManualTimeProvider time) : IVideoProvider
    {
        private readonly Dictionary<string, Func<CancellationToken, Task<VideoProviderStatus>>> _answers = [];

        public List<string> Calls { get; } = [];

        public TimeSpan Takes { get; set; }

        public Action? OnCall { get; set; }

        public void Answer(ClaimedVideoCheck claim, VideoProviderStatus status) =>
            _answers[claim.ProviderVideoId] = _ => Task.FromResult(status);

        public void Fail(ClaimedVideoCheck claim, VideoProviderFailure failure) =>
            _answers[claim.ProviderVideoId] = _ => throw new VideoProviderUnavailableException(failure);

        /// <summary>A call that only ends when its token is cancelled (the clock moves past its timeout first).</summary>
        public void Hang(ClaimedVideoCheck claim) =>
            _answers[claim.ProviderVideoId] = async token =>
            {
                time.Advance(TimeSpan.FromSeconds(6));
                await Task.Delay(Timeout.Infinite, token);
                throw new InvalidOperationException("unreachable");
            };

        public Task<VideoProviderStatus> GetStatusAsync(string providerVideoId, CancellationToken cancellationToken = default)
        {
            Calls.Add(providerVideoId);
            OnCall?.Invoke();
            if (Takes > TimeSpan.Zero)
            {
                time.Advance(Takes);
            }

            return _answers[providerVideoId](cancellationToken);
        }

        public Task<VideoUploadTicket> CreateUploadAsync(Guid videoId, VideoUploadLimits limits, long sizeBytes, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<VideoPreviewTicket> CreatePreviewAsync(string providerVideoId, TimeSpan lifetime, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
