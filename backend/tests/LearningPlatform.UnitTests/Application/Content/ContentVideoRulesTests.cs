using FluentValidation;
using LearningPlatform.Application.Common.Localization;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Content.Videos;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.UnitTests.Application.Content;

/// <summary>
/// L3.1 video rules without a database: the Topic/Subtopic anchor rule (D2), the upload limits and their ranges (D3), how
/// a provider report maps to a status change, what a video response shows, and the request validators.
/// </summary>
public sealed class ContentVideoRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    // ---------------------------------------------------------------- anchors (D2)

    [Theory]
    [InlineData(ContentAnchorKind.Topic, true)]
    [InlineData(ContentAnchorKind.Subtopic, true)]
    [InlineData(ContentAnchorKind.Class, false)]
    [InlineData(ContentAnchorKind.Subject, false)]
    [InlineData(ContentAnchorKind.Chapter, false)]
    public void AllowsVideo_OnlyTopicAndSubtopic(ContentAnchorKind anchor, bool allowed) =>
        Assert.Equal(allowed, ContentWorkflowPolicy.AllowsVideo(anchor));

    // ---------------------------------------------------------------- limits (D3)

    [Fact]
    public void Limits_DefaultIsTwoGigabytesAndSixtyMinutes()
    {
        Assert.Equal(2L * 1024 * 1024 * 1024, VideoUploadLimits.Default.MaxBytes);
        Assert.Equal(60 * 60, VideoUploadLimits.Default.MaxDurationSeconds);
        Assert.True(VideoUploadLimits.Default.IsValid);
    }

    [Theory]
    [InlineData(VideoUploadLimits.MinBytes, VideoUploadLimits.MinDurationSeconds, true)]
    [InlineData(VideoUploadLimits.UpperBytes, VideoUploadLimits.UpperDurationSeconds, true)]
    [InlineData(VideoUploadLimits.MinBytes - 1, 3600, false)]
    [InlineData(VideoUploadLimits.UpperBytes + 1, 3600, false)]
    [InlineData(VideoUploadLimits.DefaultMaxBytes, VideoUploadLimits.MinDurationSeconds - 1, false)]
    [InlineData(VideoUploadLimits.DefaultMaxBytes, VideoUploadLimits.UpperDurationSeconds + 1, false)]
    [InlineData(0, 0, false)]
    public void Limits_AreValidOnlyInTheirRanges(long maxBytes, int maxDurationSeconds, bool valid) =>
        Assert.Equal(valid, new VideoUploadLimits(maxBytes, maxDurationSeconds).IsValid);

    // ---------------------------------------------------------------- provider reports

    /// <summary>Reports while the upload address is still valid (the A11 grace is tested on its own below).</summary>
    public static TheoryData<VideoStatus, VideoProviderState, VideoStatus?, VideoFailure?> Reports => new()
    {
        { VideoStatus.AwaitingUpload, VideoProviderState.AwaitingUpload, null, null },
        { VideoStatus.AwaitingUpload, VideoProviderState.Processing, VideoStatus.Processing, null },
        { VideoStatus.AwaitingUpload, VideoProviderState.Ready, VideoStatus.Ready, null },
        { VideoStatus.AwaitingUpload, VideoProviderState.Failed, VideoStatus.Failed, VideoFailure.ProviderError },
        { VideoStatus.AwaitingUpload, VideoProviderState.Missing, null, null },
        { VideoStatus.Processing, VideoProviderState.Processing, null, null },
        { VideoStatus.Processing, VideoProviderState.AwaitingUpload, null, null },
        { VideoStatus.Processing, VideoProviderState.Ready, VideoStatus.Ready, null },
        { VideoStatus.Processing, VideoProviderState.Failed, VideoStatus.Failed, VideoFailure.ProviderError },
        { VideoStatus.Processing, VideoProviderState.Missing, null, null },
        // Final or never uploaded: a report changes nothing.
        { VideoStatus.Ready, VideoProviderState.Failed, null, null },
        { VideoStatus.Ready, VideoProviderState.Missing, null, null },
        { VideoStatus.Failed, VideoProviderState.Ready, null, null },
        { VideoStatus.Abandoned, VideoProviderState.Ready, null, null },
        { VideoStatus.Reserved, VideoProviderState.Ready, null, null },
    };

    [Theory]
    [MemberData(nameof(Reports))]
    public void ChangeOf_MapsAProviderReportToAStatusChange(VideoStatus current, VideoProviderState reported, VideoStatus? expected, VideoFailure? failure)
    {
        var change = ContentVideoHandlers.ChangeOf(Row(current), new VideoProviderStatus(reported, 1_000, 120), Now);

        Assert.Equal(expected, change?.Status);
        Assert.Equal(failure, change?.Failure);
    }

    /// <summary>L3.2a decision A11: Missing only after the upload address expired plus 15 minutes.</summary>
    public static TheoryData<VideoStatus, VideoProviderState, int, VideoStatus?> GraceReports => new()
    {
        // Seconds after the upload address expired.
        { VideoStatus.AwaitingUpload, VideoProviderState.Missing, 0, null },
        { VideoStatus.AwaitingUpload, VideoProviderState.Missing, (15 * 60) - 1, null },
        { VideoStatus.AwaitingUpload, VideoProviderState.Missing, 15 * 60, VideoStatus.Failed },
        { VideoStatus.AwaitingUpload, VideoProviderState.AwaitingUpload, (15 * 60) - 1, null },
        { VideoStatus.AwaitingUpload, VideoProviderState.AwaitingUpload, 15 * 60, VideoStatus.Failed },
        { VideoStatus.Processing, VideoProviderState.Missing, (15 * 60) - 1, null },
        { VideoStatus.Processing, VideoProviderState.Missing, 15 * 60, VideoStatus.Failed },
        // A processing video still waiting is not a lost upload; a late Ready still counts.
        { VideoStatus.Processing, VideoProviderState.AwaitingUpload, 3600, null },
        { VideoStatus.AwaitingUpload, VideoProviderState.Ready, 3600, VideoStatus.Ready },
    };

    [Theory]
    [MemberData(nameof(GraceReports))]
    public void ChangeOf_MissingOnlyAfterTheUploadAddressExpiredPlusTheGrace(
        VideoStatus current, VideoProviderState reported, int secondsAfterExpiry, VideoStatus? expected)
    {
        var row = Row(current);
        var change = ContentVideoHandlers.ChangeOf(row, new VideoProviderStatus(reported, 1_000, 120), row.UploadExpiresAt!.Value.AddSeconds(secondsAfterExpiry));

        Assert.Equal(expected, change?.Status);
        Assert.Equal(expected == VideoStatus.Failed ? VideoFailure.Missing : null, change?.Failure);
        Assert.Equal(TimeSpan.FromMinutes(15), ContentVideoHandlers.MissingGrace);
    }

    [Fact]
    public void ChangeOf_Ready_CarriesSizeAndDuration_Processing_OnlyTheSize()
    {
        var ready = ContentVideoHandlers.ChangeOf(Row(VideoStatus.Processing), new VideoProviderStatus(VideoProviderState.Ready, 5_000, 300), Now)!;
        Assert.Equal((5_000L, 300), (ready.SizeBytes!.Value, ready.DurationSeconds!.Value));

        var processing = ContentVideoHandlers.ChangeOf(Row(VideoStatus.AwaitingUpload), new VideoProviderStatus(VideoProviderState.Processing, 5_000, 300), Now)!;
        Assert.Equal((5_000L, (int?)null), (processing.SizeBytes!.Value, processing.DurationSeconds));
    }

    // ---------------------------------------------------------------- responses

    [Fact]
    public void ToResponse_ShowsTheUploadExpiryOnlyWhileAwaitingTheUpload_AndNeverTheProviderId()
    {
        var awaiting = ContentVideoHandlers.ToResponse(Row(VideoStatus.AwaitingUpload) with { UploadExpiresAt = Now.AddMinutes(30) });
        Assert.Equal(Now.AddMinutes(30), awaiting.UploadExpiresAt);
        Assert.Equal("AwaitingUpload", awaiting.Status);

        var processing = ContentVideoHandlers.ToResponse(Row(VideoStatus.Processing) with { UploadExpiresAt = Now.AddMinutes(30) });
        Assert.Null(processing.UploadExpiresAt);

        var failed = ContentVideoHandlers.ToResponse(Row(VideoStatus.Failed) with { FailureCode = VideoFailure.TooLong });
        Assert.Equal("TooLong", failed.FailureCode);

        Assert.DoesNotContain(typeof(ContentVideoResponse).GetProperties(), property => property.Name.Contains("Provider", StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------- validators

    [Fact]
    public async Task CreateValidator_NeedsAKnownAnchorKindAnIdAndDistinctValidTranslations()
    {
        var validator = new CreateVideoRequestValidator(new Settings());
        Assert.True((await validator.ValidateAsync(new CreateVideoRequest("Topic", Guid.NewGuid(), [new("bn", "শিরোনাম", "বিবরণ")]))).IsValid);
        // The anchor kind is checked by name here; the Topic/Subtopic rule is a business rule (422) in the handler.
        Assert.True((await validator.ValidateAsync(new CreateVideoRequest("Class", Guid.NewGuid(), [new("bn", "T", "D")]))).IsValid);
        Assert.False((await validator.ValidateAsync(new CreateVideoRequest("topic ", Guid.NewGuid(), [new("bn", "T", "D")]))).IsValid);
        Assert.False((await validator.ValidateAsync(new CreateVideoRequest("Topic", Guid.Empty, [new("bn", "T", "D")]))).IsValid);
        Assert.False((await validator.ValidateAsync(new CreateVideoRequest("Topic", Guid.NewGuid(), [new("bn", "T", "D"), new("bn", "T2", "D2")]))).IsValid);
        Assert.False((await validator.ValidateAsync(new CreateVideoRequest("Topic", Guid.NewGuid(), [new("bn", " ", "D")]))).IsValid);
    }

    [Fact]
    public async Task SaveDraftValidator_NeedsAWellFormedVersionToken()
    {
        var validator = new SaveVideoDraftRequestValidator(new Settings());
        Assert.True((await validator.ValidateAsync(new SaveVideoDraftRequest("12", [new("bn", "T", "D")]))).IsValid);
        Assert.False((await validator.ValidateAsync(new SaveVideoDraftRequest("", [new("bn", "T", "D")]))).IsValid);
        Assert.False((await validator.ValidateAsync(new SaveVideoDraftRequest("x", [new("bn", "T", "D")]))).IsValid);
    }

    [Fact]
    public async Task ReserveUploadValidator_NeedsAWellFormedVersionTokenAndAPositiveSize()
    {
        var validator = new ReserveVideoUploadRequestValidator();
        Assert.True((await validator.ValidateAsync(new ReserveVideoUploadRequest("12", 1))).IsValid);
        Assert.True((await validator.ValidateAsync(new ReserveVideoUploadRequest("12", VideoUploadLimits.UpperBytes + 1))).IsValid); // the limit is the handler's
        Assert.False((await validator.ValidateAsync(new ReserveVideoUploadRequest("12", 0))).IsValid);
        Assert.False((await validator.ValidateAsync(new ReserveVideoUploadRequest("12", -5))).IsValid);
        Assert.False((await validator.ValidateAsync(new ReserveVideoUploadRequest("x", 10))).IsValid);
    }

    /// <summary>A video whose upload address (when it has one) is valid until 30 minutes after <see cref="Now"/>.</summary>
    private static ContentVideoRow Row(VideoStatus status) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), status == VideoStatus.Reserved ? null : "provider-id", status, null,
            VideoUploadLimits.DefaultMaxBytes, VideoUploadLimits.DefaultMaxDurationSeconds, null, null,
            status == VideoStatus.Reserved ? null : Now.AddMinutes(30), Now, Now, null);

    private sealed class Settings : ILocalizationSettingsReader
    {
        public Task<LocalizationSettings> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LocalizationSettings("bn", SupportedLanguages.All));
    }
}
