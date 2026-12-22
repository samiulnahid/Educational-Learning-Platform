using LearningPlatform.Domain.Assessment;

namespace LearningPlatform.Application.Assessment.Mistakes;

/// <summary>
/// L8a mistake reads (Decision I3; no tracking, nothing written). Mistakes are not stored: they are derived, per question
/// version, from the Student's graded MCQ answers, which the database keeps final (submitted quiz attempts, finished test
/// attempts, submitted revision attempts). So one record per version exists by construction (decision 3), a test's answers
/// count only once its results are released (decision 4, the same rule as <see cref="TestSchedule.ResultsReleased(TestRow, DateTimeOffset)"/>),
/// and nothing can drift out of step with the attempts.
/// </summary>
public interface IStudentMistakeReadQueries
{
    /// <summary>
    /// Every mistake of the Student in the classes (a version with at least one eligible wrong answer), aggregated in SQL;
    /// eligible: a submitted quiz or revision attempt, or a finished test attempt whose results are released at
    /// <paramref name="now"/>. A CQ answer is never a mistake (decision 9).
    /// </summary>
    Task<IReadOnlyList<MistakeRow>> ListAsync(Guid studentId, IReadOnlyCollection<Guid> classIds, DateTimeOffset now, CancellationToken cancellationToken = default);
}

/// <summary>Where an answer was given.</summary>
public enum MistakeSourceKind
{
    Quiz,
    Test,
    Revision,
}

/// <summary>
/// One mistake. <c>IsOpen</c>: the latest eligible answer of the version is wrong (a tie counts as wrong);
/// <c>ResolvedAt</c>: when resolved, the first correct answer after the latest wrong one. <c>PreviewSourced</c>: the
/// Student answered the version in a quiz or test that is a free preview now (the free-preview exception, decision 6).
/// </summary>
public sealed record MistakeRow(
    Guid VersionId,
    Guid ItemId,
    Guid ClassId,
    int WrongCount,
    DateTimeOffset FirstWrongAt,
    DateTimeOffset LastWrongAt,
    bool IsOpen,
    DateTimeOffset? ResolvedAt,
    MistakeSourceKind LastWrongKind,
    Guid LastWrongAttemptId,
    bool PreviewSourced);

/// <summary>
/// Revision attempt writes (L8a), explicit SQL inside <c>ITransactionRunner</c>. One InProgress revision per Student and
/// class (a partial unique index: a concurrent start loses and resumes the winner's); questions are fixed when it starts
/// and each answer is written once; a Submitted revision is final (database triggers).
/// </summary>
public interface IRevisionAttemptRepository
{
    /// <summary>Inserts the attempt unless the Student already has an InProgress revision of the class (then <c>false</c>, nothing written).</summary>
    Task<bool> TryInsertAsync(NewRevisionAttempt attempt, CancellationToken cancellationToken = default);

    Task InsertQuestionAsync(Guid attemptId, NewAttemptQuestion question, CancellationToken cancellationToken = default);

    /// <summary>Locks the Student's revision attempt (<c>FOR UPDATE</c>) and reads it; <c>null</c> when it is not theirs.</summary>
    Task<RevisionAttemptRow?> LockAsync(Guid attemptId, Guid studentId, CancellationToken cancellationToken = default);

    Task AnswerAsync(Guid attemptId, int position, IReadOnlyList<Guid> selectedOptionIds, bool isCorrect, CancellationToken cancellationToken = default);

    Task SubmitAsync(Guid attemptId, int correctCount, DateTimeOffset at, CancellationToken cancellationToken = default);
}

/// <summary>Revision attempt reads (no tracking); always for one Student.</summary>
public interface IRevisionAttemptReadQueries
{
    Task<Guid?> FindInProgressAsync(Guid studentId, Guid classId, CancellationToken cancellationToken = default);

    /// <summary>The Student's InProgress revision of each class that has one.</summary>
    Task<IReadOnlyDictionary<Guid, Guid>> FindInProgressByClassAsync(Guid studentId, IReadOnlyCollection<Guid> classIds, CancellationToken cancellationToken = default);

    Task<RevisionAttemptRow?> GetAsync(Guid attemptId, Guid studentId, CancellationToken cancellationToken = default);
}

public sealed record NewRevisionAttempt(Guid Id, Guid StudentId, Guid ClassId, int QuestionCount, DateTimeOffset StartedAt);

public sealed record RevisionAttemptRow(
    Guid Id,
    Guid StudentId,
    Guid ClassId,
    QuizAttemptStatus Status,
    int QuestionCount,
    int? CorrectCount,
    DateTimeOffset StartedAt,
    DateTimeOffset? SubmittedAt,
    IReadOnlyList<AttemptQuestionRow> Questions);
