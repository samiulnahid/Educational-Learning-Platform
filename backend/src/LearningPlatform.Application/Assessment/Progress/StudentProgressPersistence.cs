using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Assessment.Progress;

/// <summary>
/// L7a reads (Decision I3; no tracking, nothing written): the published quizzes and tests of the approved classes and the
/// Student's attempt history. The visible academic tree comes from <see cref="Academic.IVisibleClassTreeReader"/>; the
/// Student's latest results from the existing <see cref="IQuizAttemptReadQueries"/> and <see cref="ITestAttemptReadQueries"/>.
/// </summary>
public interface IStudentProgressReadQueries
{
    /// <summary>The Published quizzes of the classes: class and anchor only (visibility is decided against the visible tree).</summary>
    Task<IReadOnlyList<ProgressActivity>> ListPublishedQuizzesAsync(IReadOnlyCollection<Guid> classIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// The Published tests of the classes, projected to what progress needs: class, anchor, window, whether a question is a
    /// CQ and the explicit release (no texts or question rows).
    /// </summary>
    Task<IReadOnlyList<ProgressTest>> ListPublishedTestsAsync(IReadOnlyCollection<Guid> classIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// The Student's attempts in the classes, newest first (start time, then id), paged in SQL; only quizzes or only tests
    /// when <paramref name="kind"/> is given. With the quizzes and tests of the page, whatever their status now (an archived
    /// one keeps its history).
    /// </summary>
    Task<AttemptHistoryPage> ListAttemptsAsync(
        Guid studentId, IReadOnlyCollection<Guid> classIds, AttemptKind? kind, int page, int pageSize, CancellationToken cancellationToken = default);
}

/// <summary>Quiz or test.</summary>
public enum AttemptKind
{
    Quiz,
    Test,
}

/// <summary>A published quiz: its class and anchor.</summary>
public sealed record ProgressActivity(Guid Id, Guid ClassId, ContentAnchorKind AnchorKind, Guid AnchorId);

/// <summary>
/// A published test as progress needs it. <see cref="HasCqQuestions"/> and <see cref="ResultsReleasedAt"/> mean what they
/// mean on <see cref="TestRow"/>, and <see cref="ResultsReleased"/> is the same rule (<see cref="TestSchedule"/>).
/// </summary>
public sealed record ProgressTest(
    Guid Id,
    Guid ClassId,
    ContentAnchorKind AnchorKind,
    Guid AnchorId,
    DateTimeOffset OpensAt,
    DateTimeOffset ClosesAt,
    bool HasCqQuestions,
    DateTimeOffset? ResultsReleasedAt)
{
    public bool ResultsReleased(DateTimeOffset now) => TestSchedule.ResultsReleased(HasCqQuestions, ResultsReleasedAt, ClosesAt, now);
}

/// <summary>
/// One attempt in the history. <c>Finished</c>: submitted (or, for a test, expired). For a quiz every question is an MCQ
/// and there is no CQ; for a test <c>McqQuestionCount</c> is counted from its answers and <c>CqMarks</c>/<c>CqMaxMarks</c>
/// from its CQ parts (marks awarded so far: the caller shows them only after the release).
/// </summary>
public sealed record AttemptHistoryRow(
    AttemptKind Kind,
    Guid AttemptId,
    Guid ActivityId,
    Guid ClassId,
    string Status,
    bool Finished,
    int? AttemptNumber,
    int QuestionCount,
    int? CorrectCount,
    int McqQuestionCount,
    int CqMarks,
    int CqMaxMarks,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt);

/// <summary>A page of the history and the quizzes and tests it names.</summary>
public sealed record AttemptHistoryPage(
    IReadOnlyList<AttemptHistoryRow> Items,
    int TotalCount,
    IReadOnlyDictionary<Guid, QuizRow> Quizzes,
    IReadOnlyDictionary<Guid, TestRow> Tests);
