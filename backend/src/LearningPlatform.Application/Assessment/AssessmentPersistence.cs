using LearningPlatform.Domain.Assessment;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Assessment;

/// <summary>
/// Quiz writes (L5; Decision I3), explicit SQL in Infrastructure. Every method except <see cref="LocateAsync"/> runs
/// inside <c>ITransactionRunner</c>; lock order: the academic class lock first, then the quiz row (the same order as
/// content writes). The database checks the invariants again (texts and rules change only while the quiz is a Draft,
/// whitelisted status changes, Archived is final, nothing is deleted).
/// </summary>
public interface IQuizRepository
{
    /// <summary>The class of a quiz, without a lock; <c>null</c> when it does not exist.</summary>
    Task<Guid?> LocateAsync(Guid quizId, CancellationToken cancellationToken = default);

    /// <summary>Locks the quiz row (<c>FOR UPDATE</c>, or <c>FOR SHARE</c> when <paramref name="shared"/>) and reads it with its texts and rules.</summary>
    Task<QuizRow?> LockAsync(Guid quizId, bool shared, CancellationToken cancellationToken = default);

    Task InsertAsync(NewQuiz quiz, CancellationToken cancellationToken = default);

    /// <summary>Replaces every text and rule of a Draft quiz.</summary>
    Task ReplaceContentAsync(Guid quizId, IReadOnlyList<QuizText> texts, IReadOnlyList<QuizRuleRow> rules, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>Draft → Published, recording the reviewer who approved it (never the author: the database refuses it).</summary>
    Task PublishAsync(Guid quizId, Guid publishedBy, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>
    /// Unpublish (Published → Draft) or archive (→ Archived); both clear the current publisher, so a republish needs a
    /// new reviewer. Publishing is <see cref="PublishAsync"/>.
    /// </summary>
    Task SetStatusAsync(Guid quizId, QuizStatus from, QuizStatus to, DateTimeOffset at, CancellationToken cancellationToken = default);

    Task SetPreviewAsync(Guid quizId, bool preview, CancellationToken cancellationToken = default);
}

/// <summary>Quiz reads (no tracking).</summary>
public interface IQuizReadQueries
{
    Task<QuizRow?> GetAsync(Guid quizId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The quizzes anchored exactly to one anchor, paged in SQL: every status newest first, or only Published ones
    /// oldest first when <paramref name="publishedOnly"/> (the Student list).
    /// </summary>
    Task<(IReadOnlyList<QuizRow> Items, int TotalCount)> ListAsync(
        ContentAnchorKind anchorKind, Guid anchorId, bool publishedOnly, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// The question pool of a quiz anchor (OB-42): every Active McqQuestion item of the class anchored at or below the
    /// anchor whose pointer names its Published version and whose own anchor chain is visible now (every node
    /// Published, not deleted, edition Active), except the questions reserved for tests (L6.1). Ids and difficulty only.
    /// </summary>
    Task<IReadOnlyList<PoolQuestion>> GetPoolAsync(Guid classId, ContentAnchorKind anchorKind, Guid anchorId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Attempt writes (L5), explicit SQL inside <c>ITransactionRunner</c>. One InProgress attempt per Student and quiz (a
/// partial unique index: a concurrent start loses and resumes the winner's attempt); questions are fixed when the
/// attempt starts and each answer is written once; a Submitted attempt is final (database triggers).
/// </summary>
public interface IQuizAttemptRepository
{
    /// <summary>
    /// Locks the given question versions <c>FOR SHARE</c> (a concurrent withdrawal or supersede waits for this
    /// transaction) and returns those that are still Published.
    /// </summary>
    Task<IReadOnlySet<Guid>> LockPublishedVersionsAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken = default);

    /// <summary>Inserts the attempt unless the Student already has an InProgress one for the quiz (then <c>false</c>, nothing written).</summary>
    Task<bool> TryInsertAsync(NewQuizAttempt attempt, CancellationToken cancellationToken = default);

    Task InsertQuestionAsync(Guid attemptId, NewAttemptQuestion question, CancellationToken cancellationToken = default);

    /// <summary>Locks the Student's attempt (<c>FOR UPDATE</c>) and reads it with its questions; <c>null</c> when it is not theirs.</summary>
    Task<AttemptRow?> LockAsync(Guid attemptId, Guid studentId, CancellationToken cancellationToken = default);

    Task AnswerAsync(Guid attemptId, int position, IReadOnlyList<Guid> selectedOptionIds, bool isCorrect, CancellationToken cancellationToken = default);

    Task SubmitAsync(Guid attemptId, int correctCount, DateTimeOffset at, CancellationToken cancellationToken = default);
}

/// <summary>Attempt reads (no tracking); always for one Student.</summary>
public interface IQuizAttemptReadQueries
{
    Task<Guid?> FindInProgressAsync(Guid quizId, Guid studentId, CancellationToken cancellationToken = default);

    Task<AttemptRow?> GetAsync(Guid attemptId, Guid studentId, CancellationToken cancellationToken = default);

    /// <summary>For each quiz: the Student's InProgress attempt and latest submitted result.</summary>
    Task<IReadOnlyDictionary<Guid, StudentQuizState>> GetStatesAsync(Guid studentId, IReadOnlyCollection<Guid> quizIds, CancellationToken cancellationToken = default);
}

public sealed record QuizText(string LanguageCode, string Title, string? Description);

/// <summary>A selection rule; its position is its index + 1.</summary>
public sealed record QuizRuleRow(QuestionDifficulty? Difficulty, int QuestionCount);

public sealed record NewQuiz(Guid Id, Guid ClassId, ContentAnchorKind AnchorKind, Guid AnchorId, Guid CreatedBy, DateTimeOffset CreatedAt);

public sealed record QuizRow(
    Guid Id,
    Guid ClassId,
    ContentAnchorKind AnchorKind,
    Guid AnchorId,
    QuizStatus Status,
    bool IsPreview,
    Guid CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PublishedAt,
    Guid? PublishedBy,
    uint Version,
    IReadOnlyList<QuizText> Texts,
    IReadOnlyList<QuizRuleRow> Rules)
{
    public int QuestionCount => Rules.Sum(rule => rule.QuestionCount);
}

public sealed record PoolQuestion(Guid ItemId, Guid VersionId, QuestionDifficulty Difficulty);

public sealed record NewQuizAttempt(Guid Id, Guid QuizId, Guid StudentId, Guid ClassId, int QuestionCount, DateTimeOffset StartedAt);

public sealed record NewAttemptQuestion(int Position, Guid ItemId, Guid VersionId, IReadOnlyList<Guid> OptionOrder);

public sealed record AttemptRow(
    Guid Id,
    Guid QuizId,
    Guid StudentId,
    Guid ClassId,
    QuizAttemptStatus Status,
    int QuestionCount,
    int? CorrectCount,
    DateTimeOffset StartedAt,
    DateTimeOffset? SubmittedAt,
    IReadOnlyList<AttemptQuestionRow> Questions);

public sealed record AttemptQuestionRow(
    int Position, Guid ItemId, Guid VersionId, IReadOnlyList<Guid> OptionOrder, IReadOnlyList<Guid>? SelectedOptionIds, bool? IsCorrect);

public sealed record StudentQuizState(Guid? InProgressAttemptId, Guid? LastAttemptId, int? LastCorrectCount, int? LastQuestionCount, DateTimeOffset? LastSubmittedAt);
