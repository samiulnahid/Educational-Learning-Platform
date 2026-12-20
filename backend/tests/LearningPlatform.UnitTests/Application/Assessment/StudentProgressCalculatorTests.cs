using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Assessment;
using LearningPlatform.Application.Assessment.Progress;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.UnitTests.Application.Assessment;

/// <summary>L7a aggregation: roll-up through the visible tree, latest results, release gating, MCQ and CQ apart, raw counts.</summary>
public sealed class StudentProgressCalculatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid ClassId = Guid.NewGuid();
    private static readonly Guid OtherClass = Guid.NewGuid();
    private static readonly Guid Subject = Guid.NewGuid();
    private static readonly Guid Chapter = Guid.NewGuid();
    private static readonly Guid Topic = Guid.NewGuid();
    private static readonly Guid Subtopic = Guid.NewGuid();

    private static readonly IReadOnlyList<VisibleTreeSubject> Tree =
    [
        new(Subject, "bn", [new("bn", "S", null)],
        [
            new(Chapter, [new("bn", "C", null)],
            [
                new(Topic, [new("bn", "T", null)], [Subtopic]),
            ]),
        ]),
    ];

    [Fact]
    public void Calculate_SubtopicQuiz_CountsForItsTopicChapterSubjectAndClass()
    {
        var quiz = new ProgressActivity(Guid.NewGuid(), ClassId, ContentAnchorKind.Subtopic, Subtopic);
        var states = new Dictionary<Guid, StudentQuizState> { [quiz.Id] = new(null, Guid.NewGuid(), 3, 5, Now) };

        var result = StudentProgressCalculator.Calculate(ClassId, Tree, [quiz], states, [], new Dictionary<Guid, StudentTestState>(), Now);

        var expected = new StudentPracticeProgress(1, 1, 3, 5);
        Assert.All(new[] { result.Class, result.Node(Subject), result.Node(Chapter), result.Node(Topic) },
            tally => Assert.Equal(expected, tally.Practice.ToResponse()));
    }

    [Fact]
    public void Calculate_ClassAnchoredQuiz_CountsForTheClassOnly()
    {
        var quiz = new ProgressActivity(Guid.NewGuid(), ClassId, ContentAnchorKind.Class, ClassId);

        var result = StudentProgressCalculator.Calculate(ClassId, Tree, [quiz], new Dictionary<Guid, StudentQuizState>(), [], new Dictionary<Guid, StudentTestState>(), Now);

        Assert.Equal(new StudentPracticeProgress(1, 0, 0, 0), result.Class.Practice.ToResponse());
        Assert.Equal(new StudentPracticeProgress(0, 0, 0, 0), result.Node(Subject).Practice.ToResponse());
    }

    [Fact]
    public void Calculate_HiddenAnchorOrOtherClass_IsNotCounted()
    {
        var hidden = new ProgressActivity(Guid.NewGuid(), ClassId, ContentAnchorKind.Topic, Guid.NewGuid());
        var elsewhere = new ProgressActivity(Guid.NewGuid(), OtherClass, ContentAnchorKind.Subject, Subject);

        var result = StudentProgressCalculator.Calculate(ClassId, Tree, [hidden, elsewhere], new Dictionary<Guid, StudentQuizState>(), [], new Dictionary<Guid, StudentTestState>(), Now);

        Assert.Equal(new StudentPracticeProgress(0, 0, 0, 0), result.Class.Practice.ToResponse());
    }

    [Fact]
    public void Calculate_InProgressQuizOnly_IsAvailableButNotAttempted()
    {
        var quiz = new ProgressActivity(Guid.NewGuid(), ClassId, ContentAnchorKind.Subject, Subject);
        var states = new Dictionary<Guid, StudentQuizState> { [quiz.Id] = new(Guid.NewGuid(), null, null, null, null) };

        var result = StudentProgressCalculator.Calculate(ClassId, Tree, [quiz], states, [], new Dictionary<Guid, StudentTestState>(), Now);

        Assert.Equal(new StudentPracticeProgress(1, 0, 0, 0), result.Class.Practice.ToResponse());
    }

    [Fact]
    public void Calculate_McqTestBeforeTheClose_IsAwaitingResults_WithNoScore()
    {
        var test = Test(ClassId, closes: Now.AddMinutes(5));
        var result = Calculate(test, Finished(test, correct: 4, mcq: 5));

        Assert.Equal(new StudentTestProgress(1, 1, 1, 0, 0, 0, 0), result.Class.Tests.ToResponse());
    }

    [Fact]
    public void Calculate_McqTestAfterTheClose_CountsItsMcqScore()
    {
        var test = Test(ClassId, closes: Now.AddMinutes(-1));
        var result = Calculate(test, Finished(test, correct: 4, mcq: 5));

        Assert.Equal(new StudentTestProgress(1, 1, 0, 4, 5, 0, 0), result.Class.Tests.ToResponse());
    }

    [Fact]
    public void Calculate_CqTestClosedButNotReleased_ShowsNoMcqScoreAndNoMarks()
    {
        var test = Test(ClassId, closes: Now.AddMinutes(-1), withCq: true);
        var result = Calculate(test, Finished(test, correct: 1, mcq: 1, cqMarks: 3, cqMax: 5));

        Assert.Equal(new StudentTestProgress(1, 1, 1, 0, 0, 0, 0), result.Class.Tests.ToResponse());
    }

    [Fact]
    public void Calculate_CqTestReleased_ReportsMcqAndCqApart()
    {
        var test = Test(ClassId, closes: Now.AddMinutes(-1), withCq: true, released: Now.AddSeconds(-1));
        var result = Calculate(test, Finished(test, correct: 1, mcq: 1, cqMarks: 3, cqMax: 5));

        Assert.Equal(new StudentTestProgress(1, 1, 0, 1, 1, 3, 5), result.Class.Tests.ToResponse());
    }

    [Fact]
    public void Calculate_TestNotOpenYet_IsNotCounted()
    {
        var test = Test(ClassId, closes: Now.AddDays(2), opens: Now.AddDays(1));
        var result = Calculate(test, null);

        Assert.Equal(new StudentTestProgress(0, 0, 0, 0, 0, 0, 0), result.Class.Tests.ToResponse());
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("Quiz", AttemptKind.Quiz)]
    [InlineData("Test", AttemptKind.Test)]
    public void ParseKind_ExactNames_AreParsed(string? kind, AttemptKind? expected)
    {
        Assert.True(StudentAttemptListRequestRules.IsValidKind(kind));
        Assert.Equal(expected, StudentAttemptListRequestRules.ParseKind(kind));
    }

    [Theory]
    [InlineData("quiz")]
    [InlineData("TEST")]
    [InlineData("")]
    [InlineData("Lesson")]
    public void IsValidKind_OtherValues_AreRefused(string kind) =>
        Assert.False(StudentAttemptListRequestRules.IsValidKind(kind));

    [Theory]
    [InlineData(false, false, -1)]
    [InlineData(false, false, 1)]
    [InlineData(true, false, -1)]
    [InlineData(true, false, 1)]
    [InlineData(true, true, -1)]
    [InlineData(true, true, 1)]
    [InlineData(false, true, 1)]
    public void ResultsReleased_ProjectedTest_MatchesTheFullTestRule(bool withCq, bool released, int closesInMinutes)
    {
        var closes = Now.AddMinutes(closesInMinutes);
        DateTimeOffset? releasedAt = released ? Now.AddSeconds(-1) : null;
        var questions = new List<TestQuestionRow> { new(1, Guid.NewGuid(), Guid.NewGuid()) };
        if (withCq)
        {
            questions.Add(new(2, Guid.NewGuid(), Guid.NewGuid(), ContentType.CqQuestion));
        }

        var full = new TestRow(
            Guid.NewGuid(), ClassId, ContentAnchorKind.Chapter, Chapter, QuizStatus.Published, false,
            new TestSettings(30, Now.AddHours(-1), closes, 1), Guid.NewGuid(), Now.AddDays(-1), Now.AddDays(-1), Guid.NewGuid(), 1,
            [new("bn", "T", null)], questions, releasedAt);
        var projected = Test(ClassId, closes, withCq: withCq, released: releasedAt);

        Assert.Equal(TestSchedule.ResultsReleased(full, Now), projected.ResultsReleased(Now));
    }

    private static StudentProgressCalculator Calculate(ProgressTest test, StudentTestState? state) =>
        StudentProgressCalculator.Calculate(
            ClassId, Tree, [], new Dictionary<Guid, StudentQuizState>(), [test],
            state is null ? new Dictionary<Guid, StudentTestState>() : new Dictionary<Guid, StudentTestState> { [test.Id] = state }, Now);

    private static ProgressTest Test(Guid classId, DateTimeOffset closes, DateTimeOffset? opens = null, bool withCq = false, DateTimeOffset? released = null) =>
        new(Guid.NewGuid(), classId, ContentAnchorKind.Chapter, Chapter, opens ?? Now.AddHours(-1), closes, withCq, released);

    private static StudentTestState Finished(ProgressTest test, int correct, int mcq, int cqMarks = 0, int cqMax = 0) =>
        new(1, null, null, Guid.NewGuid(), correct, test.HasCqQuestions ? 2 : 1, Now.AddMinutes(-2), mcq, cqMarks, cqMax);
}
