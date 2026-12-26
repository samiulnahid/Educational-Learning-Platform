using LearningPlatform.Domain.Assessment;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Assessment;

/// <summary>
/// Test writes (L6.1; Decision I3), explicit SQL in Infrastructure. Every method except <see cref="LocateAsync"/> runs
/// inside <c>ITransactionRunner</c>; lock order: the academic class lock first, then the test row, then reservation rows,
/// then question versions. The database checks the invariants again (texts, settings and questions change only while
/// the test is a Draft; a Published test has every question pinned to a Published version of a reserved item; a test
/// with attempts never returns to Draft; nothing is deleted).
/// </summary>
public interface ITestRepository
{
    /// <summary>The class of a test, without a lock; <c>null</c> when it does not exist.</summary>
    Task<Guid?> LocateAsync(Guid testId, CancellationToken cancellationToken = default);

    /// <summary>Locks the test row (<c>FOR UPDATE</c>, or <c>FOR SHARE</c> when <paramref name="shared"/>) and reads it with its texts and questions.</summary>
    Task<TestRow?> LockAsync(Guid testId, bool shared, CancellationToken cancellationToken = default);

    Task InsertAsync(NewTest test, TestSettings settings, CancellationToken cancellationToken = default);

    /// <summary>Replaces the texts, settings and (unpinned) questions of a Draft test.</summary>
    Task ReplaceContentAsync(Guid testId, IReadOnlyList<QuizText> texts, TestSettings settings, IReadOnlyList<Guid> itemIds, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>Pins each question of a Draft test to a version (position → version id); the last step before publishing.</summary>
    Task PinAsync(Guid testId, IReadOnlyDictionary<int, Guid> versions, CancellationToken cancellationToken = default);

    /// <summary>Draft → Published, recording the reviewer who approved it (never the author: the database refuses it).</summary>
    Task PublishAsync(Guid testId, Guid publishedBy, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>Published → Draft (only without attempts): clears the publisher, the preview and the pinned versions.</summary>
    Task UnpublishAsync(Guid testId, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>→ Archived (final): clears the publisher and the preview; pinned versions and attempts stay.</summary>
    Task ArchiveAsync(Guid testId, QuizStatus from, DateTimeOffset at, CancellationToken cancellationToken = default);

    Task SetPreviewAsync(Guid testId, bool preview, CancellationToken cancellationToken = default);

    Task<int> CountAttemptsAsync(Guid testId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Locks the reservation rows of the items <c>FOR SHARE</c> (a concurrent release waits for this transaction) and
    /// returns the items that are reserved.
    /// </summary>
    Task<IReadOnlySet<Guid>> LockReservedAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Locks the current published versions of the question items (MCQ and, L6.3, CQ) <c>FOR SHARE</c> (a concurrent
    /// withdrawal or supersede waits) and returns item → version for the items that have one.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, Guid>> LockPublishedVersionsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default);

    /// <summary>Locks the reservation row of an item <c>FOR UPDATE</c> (none yet: <c>null</c>).</summary>
    Task<bool?> LockReservationAsync(Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>Inserts or updates the reservation of an item.</summary>
    Task SetReservationAsync(Guid itemId, bool reserved, Guid changedBy, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>Whether a Published test whose window has not closed at <paramref name="at"/> uses the item.</summary>
    Task<bool> IsUsedByOpenTestAsync(Guid itemId, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>L6.3: whether the locked test has an attempt still InProgress and how many CQ parts of its attempts are ungraded.</summary>
    Task<(int InProgress, int Ungraded, int Attempts)> CountReleaseBlockersAsync(Guid testId, CancellationToken cancellationToken = default);

    /// <summary>L6.3: the final release of the results of a test with CQs (the database checks the same conditions).</summary>
    Task InsertReleaseAsync(Guid testId, Guid releasedBy, DateTimeOffset at, CancellationToken cancellationToken = default);
}

/// <summary>Test reads (no tracking).</summary>
public interface ITestReadQueries
{
    Task<TestRow?> GetAsync(Guid testId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The tests anchored exactly to one anchor, paged in SQL: every status newest first, or only Published ones by
    /// opening time when <paramref name="publishedOnly"/> (the Student list).
    /// </summary>
    Task<(IReadOnlyList<TestRow> Items, int TotalCount)> ListAsync(
        ContentAnchorKind anchorKind, Guid anchorId, bool publishedOnly, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// L9a: the Published tests of the given classes whose window is open at <paramref name="now"/> or opens by
    /// <paramref name="until"/> (<c>opens_at &lt;= until AND closes_at &gt; now</c>), by opening time. Unpaged (a bounded
    /// window); the caller checks each anchor's visibility, then pages.
    /// </summary>
    Task<IReadOnlyList<TestRow>> ListUpcomingAsync(
        IReadOnlyCollection<Guid> classIds, DateTimeOffset now, DateTimeOffset until, CancellationToken cancellationToken = default);

    /// <summary>For each item: its class, type and status, its current published version, difficulty, titles and reservation.</summary>
    Task<IReadOnlyDictionary<Guid, TestItemInfo>> GetItemsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// The published McqQuestion items (reserved or not) and, L6.3, CqQuestion items at or below the anchor whose own
    /// anchor chain is visible now (the L5 pool rules).
    /// </summary>
    Task<IReadOnlyList<TestCandidate>> GetCandidatesAsync(Guid classId, ContentAnchorKind anchorKind, Guid anchorId, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, int>> CountAttemptsAsync(IReadOnlyCollection<Guid> testIds, CancellationToken cancellationToken = default);

    /// <summary>L6.3: the InProgress attempts of a test (any Student) whose deadline has passed.</summary>
    Task<IReadOnlyList<Guid>> GetExpiredInProgressAsync(Guid testId, DateTimeOffset now, CancellationToken cancellationToken = default);
}

/// <summary>
/// Attempt writes (L6.1), explicit SQL inside <c>ITransactionRunner</c>. One InProgress attempt per Student and test,
/// numbered 1…max attempts (unique indexes: a concurrent start loses and writes nothing); the deadline is checked by the
/// database; selections change only while InProgress; grades and the finish are written once.
/// </summary>
public interface ITestAttemptRepository
{
    /// <summary>
    /// Serializes the Student's starts on the test until the transaction ends (taken first, before the test lock), so a
    /// concurrent start sees the winner's attempt instead of racing it.
    /// </summary>
    Task LockStartAsync(Guid testId, Guid studentId, CancellationToken cancellationToken = default);

    /// <summary>Inserts the attempt unless another one of the Student holds its number or is InProgress (then <c>false</c>).</summary>
    Task<bool> TryInsertAsync(NewTestAttempt attempt, CancellationToken cancellationToken = default);

    Task InsertAnswerAsync(Guid attemptId, Guid testId, NewTestAttemptAnswer answer, CancellationToken cancellationToken = default);

    /// <summary>L6.3: one CQ part of a new attempt's question (unanswered; position and marks copied from the version).</summary>
    Task InsertCqPartAsync(Guid attemptId, int position, Guid versionId, CqStudentPart part, CancellationToken cancellationToken = default);

    /// <summary>Locks the Student's attempt (<c>FOR UPDATE</c>) and reads it with its answers; <c>null</c> when it is not theirs.</summary>
    Task<TestAttemptRow?> LockAsync(Guid attemptId, Guid studentId, CancellationToken cancellationToken = default);

    /// <summary>L6.3: locks any attempt (<c>FOR UPDATE</c>) for its finalization by an administrator's request.</summary>
    Task<TestAttemptRow?> LockAnyAsync(Guid attemptId, CancellationToken cancellationToken = default);

    /// <summary>L6.3: replaces the typed answer of one CQ part (<c>null</c> clears it).</summary>
    Task SaveCqAnswerAsync(Guid attemptId, Guid partId, string? text, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>Replaces the saved selection of one question (empty: unanswered).</summary>
    Task SaveAnswerAsync(Guid attemptId, int position, IReadOnlyList<Guid> selectedOptionIds, CancellationToken cancellationToken = default);

    Task GradeAsync(Guid attemptId, int position, bool isCorrect, CancellationToken cancellationToken = default);

    /// <summary>InProgress → Submitted (at <paramref name="at"/>) or Expired (at the deadline), with the correct count.</summary>
    Task FinishAsync(Guid attemptId, TestAttemptStatus status, int correctCount, DateTimeOffset at, CancellationToken cancellationToken = default);
}

/// <summary>Attempt reads (no tracking); always for one Student.</summary>
public interface ITestAttemptReadQueries
{
    Task<TestAttemptRow?> GetAsync(Guid attemptId, Guid studentId, CancellationToken cancellationToken = default);

    /// <summary>For each test: how many attempts the Student made, the InProgress one and the latest finished one.</summary>
    Task<IReadOnlyDictionary<Guid, StudentTestState>> GetStatesAsync(Guid studentId, IReadOnlyCollection<Guid> testIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// The Student's InProgress attempts whose deadline has passed, on any test: also an archived test, one below a hidden
    /// anchor or one of a class the Student no longer has access to.
    /// </summary>
    Task<IReadOnlyList<Guid>> GetExpiredInProgressAsync(Guid studentId, DateTimeOffset now, CancellationToken cancellationToken = default);
}

public sealed record TestSettings(int DurationMinutes, DateTimeOffset OpensAt, DateTimeOffset ClosesAt, int MaxAttempts);

public sealed record NewTest(Guid Id, Guid ClassId, ContentAnchorKind AnchorKind, Guid AnchorId, Guid CreatedBy, DateTimeOffset CreatedAt);

/// <summary>A question of a test; <see cref="ContentType"/> is its item's (MCQ or, L6.3, CQ).</summary>
public sealed record TestQuestionRow(int Position, Guid ItemId, Guid? VersionId, ContentType ContentType = ContentType.McqQuestion);

public sealed record TestRow(
    Guid Id,
    Guid ClassId,
    ContentAnchorKind AnchorKind,
    Guid AnchorId,
    QuizStatus Status,
    bool IsPreview,
    TestSettings Settings,
    Guid CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PublishedAt,
    Guid? PublishedBy,
    uint Version,
    IReadOnlyList<QuizText> Texts,
    IReadOnlyList<TestQuestionRow> Questions,
    DateTimeOffset? ResultsReleasedAt = null)
{
    /// <summary>L6.3: whether the test has a CQ, so its results are released explicitly (L6-D17) instead of at the close.</summary>
    public bool HasCqQuestions => Questions.Any(question => question.ContentType == ContentType.CqQuestion);
}

/// <summary>A question item as a test sees it: <see cref="Titles"/> are its published version's titles (language, title).</summary>
public sealed record TestItemInfo(
    Guid ItemId,
    Guid ClassId,
    bool IsActiveMcqQuestion,
    Guid? PublishedVersionId,
    QuestionDifficulty? Difficulty,
    IReadOnlyList<(string LanguageCode, string Title)> Titles,
    bool IsReserved,
    bool IsActiveCqQuestion = false)
{
    /// <summary>An active question item a test may hold: an MCQ or, L6.3, a CQ.</summary>
    public bool IsActiveQuestion => IsActiveMcqQuestion || IsActiveCqQuestion;
}

public sealed record TestCandidate(
    Guid ItemId, Guid VersionId, QuestionDifficulty Difficulty, bool IsReserved, IReadOnlyList<(string LanguageCode, string Title)> Titles,
    ContentType ContentType = ContentType.McqQuestion);

public sealed record NewTestAttempt(
    Guid Id, Guid TestId, Guid StudentId, Guid ClassId, int AttemptNumber, int QuestionCount, DateTimeOffset StartedAt, DateTimeOffset DeadlineAt);

/// <summary>A question of a new attempt: its position in the Student's order, the test question it shows, that question's pinned version and the option order.</summary>
public sealed record NewTestAttemptAnswer(int Position, int QuestionPosition, Guid VersionId, IReadOnlyList<Guid> OptionOrder);

public sealed record TestAttemptAnswerRow(
    int Position, int QuestionPosition, Guid VersionId, IReadOnlyList<Guid> OptionOrder, IReadOnlyList<Guid>? SelectedOptionIds, bool? IsCorrect)
{
    /// <summary>L6.3: a CQ question of the attempt has no options; it is graded per part by a person.</summary>
    public bool IsCq => OptionOrder.Count == 0;
}

/// <summary>L6.3: one CQ part of an attempt: the Student's answer and its grade (the grader's identity is never shown to Students).</summary>
public sealed record TestAttemptCqPartRow(
    int Position,
    Guid PartId,
    Guid VersionId,
    int PartPosition,
    int MaxMarks,
    string? AnswerText,
    DateTimeOffset? AnsweredAt,
    int? Marks,
    string? Comment,
    Guid? GradedBy,
    DateTimeOffset? GradedAt);

public sealed record TestAttemptRow(
    Guid Id,
    Guid TestId,
    Guid StudentId,
    Guid ClassId,
    int AttemptNumber,
    TestAttemptStatus Status,
    int QuestionCount,
    int? CorrectCount,
    DateTimeOffset StartedAt,
    DateTimeOffset DeadlineAt,
    DateTimeOffset? FinishedAt,
    IReadOnlyList<TestAttemptAnswerRow> Answers,
    IReadOnlyList<TestAttemptCqPartRow>? CqParts = null)
{
    public IReadOnlyList<TestAttemptCqPartRow> Parts => CqParts ?? [];

    /// <summary>L6.3: the CQ marks awarded so far and the maximum (both 0 without CQs).</summary>
    public (int Marks, int MaxMarks) CqTotals => (Parts.Sum(part => part.Marks ?? 0), Parts.Sum(part => part.MaxMarks));

    public int McqQuestionCount => Answers.Count(answer => !answer.IsCq);
}

public sealed record StudentTestState(
    int AttemptsUsed,
    Guid? InProgressAttemptId,
    DateTimeOffset? InProgressDeadlineAt,
    Guid? LastFinishedAttemptId,
    int? LastCorrectCount,
    int? LastQuestionCount,
    DateTimeOffset? LastFinishedAt,
    int LastMcqQuestionCount = 0,
    int LastCqMarks = 0,
    int LastCqMaxMarks = 0);
