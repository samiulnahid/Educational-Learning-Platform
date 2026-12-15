using FluentValidation;
using LearningPlatform.Application.Assessment;
using LearningPlatform.Application.Common.Localization;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Domain.Assessment;

namespace LearningPlatform.UnitTests.Application.Assessment;

/// <summary>L6.1 time rules (server clock only, no grace period) and request shapes, without a database.</summary>
public sealed class TestScheduleAndValidationTests
{
    private static readonly DateTimeOffset Opens = new(2026, 12, 20, 4, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Closes = Opens.AddHours(2);
    private static readonly TestSettings Window = new(30, Opens, Closes, 1);
    private static readonly IValidator<CreateTestRequest> Create = new CreateTestRequestValidator(new Settings());
    private static readonly IValidator<SaveTestAnswerRequest> Save = new SaveTestAnswerRequestValidator();

    [Fact]
    public void StateAt_OpensInclusive_ClosesExclusive()
    {
        Assert.Equal(TestWindowState.Upcoming, TestSchedule.StateAt(Window, Opens.AddTicks(-1)));
        Assert.Equal(TestWindowState.Open, TestSchedule.StateAt(Window, Opens));
        Assert.Equal(TestWindowState.Open, TestSchedule.StateAt(Window, Closes.AddTicks(-1)));
        Assert.Equal(TestWindowState.Closed, TestSchedule.StateAt(Window, Closes));
    }

    [Fact]
    public void DeadlineFor_IsTheEarlierOfStartPlusDurationAndTheWindowClose()
    {
        Assert.Equal(Opens.AddMinutes(30), TestSchedule.DeadlineFor(Window, Opens));
        Assert.Equal(Closes, TestSchedule.DeadlineFor(Window, Closes.AddMinutes(-10)));
        Assert.Equal(Closes, TestSchedule.DeadlineFor(Window, Closes.AddMinutes(-30)));
    }

    [Fact]
    public void IsBeforeDeadline_NoGracePeriod_TheDeadlineItselfIsLate()
    {
        var deadline = Opens.AddMinutes(30);
        Assert.True(TestSchedule.IsBeforeDeadline(deadline, deadline.AddTicks(-1)));
        Assert.False(TestSchedule.IsBeforeDeadline(deadline, deadline));
    }

    [Fact]
    public void ResultsReleased_OnlyOnceTheWindowHasClosed()
    {
        Assert.False(TestSchedule.ResultsReleased(Window, Closes.AddTicks(-1)));
        Assert.True(TestSchedule.ResultsReleased(Window, Closes));
    }

    [Fact]
    public void ShuffledPositions_IsAPermutationOfOneToCount()
    {
        for (var count = 1; count <= 20; count++)
        {
            Assert.Equal(Enumerable.Range(1, count), TestSchedule.ShuffledPositions(count).Order());
        }
    }

    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(TestRules.MaxDurationMinutes, TestRules.MaxAttempts, true)]
    [InlineData(0, 1, false)]
    [InlineData(TestRules.MaxDurationMinutes + 1, 1, false)]
    [InlineData(30, 0, false)]
    [InlineData(30, TestRules.MaxAttempts + 1, false)]
    public void AreValid_DurationAndAttemptLimits(int duration, int attempts, bool expected)
    {
        Assert.Equal(expected, TestSchedule.AreValid(duration, Opens, Closes, attempts));
    }

    [Fact]
    public void AreValid_TheWindowOpensBeforeItCloses_ComparedAsInstants()
    {
        Assert.False(TestSchedule.AreValid(30, Closes, Closes, 1));
        Assert.False(TestSchedule.AreValid(30, Closes, Opens, 1));
        // The same instant in another offset is not "later".
        Assert.False(TestSchedule.AreValid(30, Opens.ToOffset(TimeSpan.FromHours(6)), Opens, 1));
    }

    [Fact]
    public async Task CreateTest_AValidRequest_Passes()
    {
        Assert.True((await Create.ValidateAsync(Request())).IsValid);
    }

    public static TheoryData<string, CreateTestRequest> InvalidTests => new()
    {
        { "no title", Request() with { Translations = [] } },
        { "an unknown anchor kind", Request() with { AnchorKind = "Lesson" } },
        { "no anchor", Request() with { AnchorId = Guid.Empty } },
        { "zero minutes", Request() with { DurationMinutes = 0 } },
        { "too long", Request() with { DurationMinutes = TestRules.MaxDurationMinutes + 1 } },
        { "zero attempts", Request() with { MaxAttempts = 0 } },
        { "too many attempts", Request() with { MaxAttempts = TestRules.MaxAttempts + 1 } },
        { "a window closing before it opens", Request() with { OpensAt = Closes, ClosesAt = Opens } },
        { "no questions", Request() with { QuestionItemIds = [] } },
        { "an empty question id", Request() with { QuestionItemIds = [Guid.Empty] } },
        { "a question twice", Request() with { QuestionItemIds = [Fixed, Fixed] } },
        { "too many questions", Request() with { QuestionItemIds = [.. Enumerable.Range(0, TestRules.MaxQuestions + 1).Select(_ => Guid.NewGuid())] } },
    };

    [Theory]
    [MemberData(nameof(InvalidTests))]
    public async Task CreateTest_AnInvalidShape_Fails(string scenario, CreateTestRequest request)
    {
        Assert.False((await Create.ValidateAsync(request)).IsValid, scenario);
    }

    [Fact]
    public async Task SaveTestAnswer_EmptyClears_NullOrTooManyOptionsFail()
    {
        Assert.True((await Save.ValidateAsync(new SaveTestAnswerRequest([]))).IsValid);
        Assert.False((await Save.ValidateAsync(new SaveTestAnswerRequest(null!))).IsValid);
        Assert.False((await Save.ValidateAsync(new SaveTestAnswerRequest([.. Enumerable.Range(0, 9).Select(_ => Guid.NewGuid())]))).IsValid);
    }

    private static readonly Guid Fixed = Guid.NewGuid();

    private static CreateTestRequest Request() =>
        new("Subject", Guid.NewGuid(), [new("bn", "Weekly test", null)], 30, Opens, Closes, 1, [Guid.NewGuid(), Guid.NewGuid()]);

    private sealed class Settings : ILocalizationSettingsReader
    {
        public Task<LocalizationSettings> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LocalizationSettings("bn", SupportedLanguages.All));
    }
}
