using LearningPlatform.Application.Content.Questions;
using LearningPlatform.Domain.Assessment;

namespace LearningPlatform.Application.Assessment;

/// <summary>
/// L6.3: the Student-safe reads of CQs in tests (Decision I3). They never read <c>content.cq_part_answers</c> directly:
/// the parts and prompts come from <c>content.cq_parts</c> and <c>content.cq_part_prompts</c>, and model answers only
/// through the database function that returns them for the Student's own attempt after the release (never a marking
/// guide).
/// </summary>
public interface ICqTestReads
{
    /// <summary>The parts of the CQ versions (position order) with their prompts; no model answer or marking guide.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<CqStudentPart>>> GetPartsAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken = default);

    /// <summary>The model answers of the Student's own finished attempt, only once the test's results are released (part id → texts).</summary>
    Task<ILookup<Guid, QuestionText>> GetReleasedModelAnswersAsync(Guid attemptId, Guid studentId, CancellationToken cancellationToken = default);
}

/// <summary>A CQ part as a Student may see it: its position, marks and prompts.</summary>
public sealed record CqStudentPart(Guid PartId, int Position, int Marks, IReadOnlyList<QuestionText> Prompts);

/// <summary>
/// L6.3 grading writes (explicit SQL inside <c>ITransactionRunner</c>). Lock order: the attempt's grader row, then the
/// part rows; the database checks the grader, the CQ author, the attempt's state and the release again.
/// </summary>
public interface IGradingRepository
{
    /// <summary>
    /// Locks the attempt's test (<c>FOR SHARE</c>, so a concurrent release is waited for) and then the attempt (<c>FOR UPDATE</c>);
    /// returns its grader, <c>null</c> when no grader was ever assigned.
    /// </summary>
    Task<GraderRow?> LockGraderAsync(Guid attemptId, CancellationToken cancellationToken = default);

    /// <summary>Assigns (or, with <c>null</c>, unassigns) the attempt's grader.</summary>
    Task SetGraderAsync(Guid attemptId, Guid? graderId, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>Sets (or changes) the grade of one CQ part of a finished attempt.</summary>
    Task GradeAsync(Guid attemptId, Guid partId, int marks, string? comment, Guid gradedBy, DateTimeOffset at, CancellationToken cancellationToken = default);
}

/// <summary>L6.3 grading reads (no tracking). Blind: no row carries the Student's identity.</summary>
public interface IGradingReadQueries
{
    /// <summary>The test and class of an attempt; <c>null</c> when it does not exist.</summary>
    Task<(Guid TestId, Guid ClassId)?> LocateAttemptAsync(Guid attemptId, CancellationToken cancellationToken = default);

    /// <summary>One attempt for grading: its state, grader and CQ parts with the Student's answers.</summary>
    Task<GradingAttemptRow?> GetAttemptAsync(Guid attemptId, CancellationToken cancellationToken = default);

    /// <summary>The finished attempts of a test with their grading progress, oldest finish first.</summary>
    Task<IReadOnlyList<GradingAttemptSummaryRow>> ListAttemptsAsync(Guid testId, CancellationToken cancellationToken = default);

    /// <summary>The authors of the CQ versions an attempt shows (who may never grade it).</summary>
    Task<IReadOnlySet<Guid>> GetCqAuthorsAsync(Guid attemptId, CancellationToken cancellationToken = default);

    Task<DateTimeOffset?> GetReleasedAtAsync(Guid testId, CancellationToken cancellationToken = default);
}

public sealed record GraderRow(Guid? GraderId, uint Version);

/// <summary>An attempt for grading (no Student identity).</summary>
public sealed record GradingAttemptRow(
    Guid Id,
    Guid TestId,
    Guid ClassId,
    TestAttemptStatus Status,
    DateTimeOffset? FinishedAt,
    Guid? GraderId,
    IReadOnlyList<TestAttemptAnswerRow> Answers,
    IReadOnlyList<TestAttemptCqPartRow> Parts);

public sealed record GradingAttemptSummaryRow(
    Guid AttemptId,
    TestAttemptStatus Status,
    DateTimeOffset? FinishedAt,
    Guid? GraderId,
    int PartCount,
    int GradedCount,
    int Marks,
    int MaxMarks);
