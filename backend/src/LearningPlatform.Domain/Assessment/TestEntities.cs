using LearningPlatform.Domain.Content;

namespace LearningPlatform.Domain.Assessment;

// L6.1 timed and scheduled MCQ tests (owner decisions of 2026-12-15). Mapped rows of the assessment schema, read without
// tracking; every write is an explicit statement in Infrastructure, and the database enforces the invariants (a test's
// questions are pinned to exact published versions when it is published and never change while it has attempts; an
// attempt's deadline is min(start + duration, window close); its answers change only while it is InProgress; a finished
// attempt never changes; nothing is deleted).

/// <summary>An attempt is InProgress until it is submitted by the Student or finalized at its deadline (Expired). Stored as text.</summary>
public enum TestAttemptStatus
{
    InProgress,
    Submitted,
    Expired,
}

/// <summary>A timed test: a fixed list of MCQ questions offered to Students during an availability window.</summary>
public sealed class Test
{
    private Test()
    {
    }

    public Guid Id { get; private set; }

    public Guid ClassId { get; private set; }

    public ContentAnchorKind AnchorKind { get; private set; }

    public Guid? SubjectId { get; private set; }

    public Guid? ChapterId { get; private set; }

    public Guid? TopicId { get; private set; }

    public Guid? SubtopicId { get; private set; }

    /// <summary>Draft, Published or Archived (the quiz lifecycle).</summary>
    public QuizStatus Status { get; private set; }

    /// <summary>A free preview (C.2 rules): Students with approved class access may take it without a subscription.</summary>
    public bool IsPreview { get; private set; }

    public int DurationMinutes { get; private set; }

    public DateTimeOffset OpensAt { get; private set; }

    /// <summary>No attempt runs past this instant; results and the answer key are released from it on.</summary>
    public DateTimeOffset ClosesAt { get; private set; }

    public int MaxAttempts { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? UpdatedAt { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    /// <summary>The independent reviewer of the current publication; never the author; set exactly while Published.</summary>
    public Guid? PublishedBy { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    /// <summary>Optimistic concurrency token: PostgreSQL's <c>xmin</c>.</summary>
    public uint Version { get; private set; }

    public Guid AnchorId => AnchorKind switch
    {
        ContentAnchorKind.Class => ClassId,
        ContentAnchorKind.Subject => SubjectId!.Value,
        ContentAnchorKind.Chapter => ChapterId!.Value,
        ContentAnchorKind.Topic => TopicId!.Value,
        _ => SubtopicId!.Value,
    };
}

/// <summary>The title and optional description of a test in one content language.</summary>
public sealed class TestTranslation
{
    private TestTranslation()
    {
    }

    public Guid TestId { get; private set; }

    public string LanguageCode { get; private set; } = null!;

    public string Title { get; private set; } = null!;

    public string? Description { get; private set; }
}

/// <summary>A question of a test, in the author's order. <see cref="VersionId"/> is pinned when the test is published.</summary>
public sealed class TestQuestion
{
    private TestQuestion()
    {
    }

    public Guid TestId { get; private set; }

    public int Position { get; private set; }

    public Guid ItemId { get; private set; }

    public Guid? VersionId { get; private set; }
}

/// <summary>A question item reserved for tests: never offered in practice quizzes while reserved.</summary>
public sealed class ReservedQuestion
{
    private ReservedQuestion()
    {
    }

    public Guid ItemId { get; private set; }

    public bool IsReserved { get; private set; }

    public Guid ChangedBy { get; private set; }

    public DateTimeOffset ChangedAt { get; private set; }
}

/// <summary>One Student's attempt at a test, with its server-computed deadline.</summary>
public sealed class TestAttempt
{
    private TestAttempt()
    {
    }

    public Guid Id { get; private set; }

    public Guid TestId { get; private set; }

    public Guid StudentId { get; private set; }

    public Guid ClassId { get; private set; }

    public int AttemptNumber { get; private set; }

    public TestAttemptStatus Status { get; private set; }

    public int QuestionCount { get; private set; }

    public int? CorrectCount { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset DeadlineAt { get; private set; }

    /// <summary>When the attempt was finished: the Student's submission, or its deadline when it expired.</summary>
    public DateTimeOffset? FinishedAt { get; private set; }
}

/// <summary>
/// A question of an attempt in the Student's order: the test question it shows (and that question's pinned version), the
/// option order shown, the saved selection (autosaved, unanswered while <c>null</c>) and the grade, set once when the
/// attempt finishes.
/// </summary>
public sealed class TestAttemptAnswer
{
    private TestAttemptAnswer()
    {
    }

    public Guid AttemptId { get; private set; }

    public int Position { get; private set; }

    public Guid TestId { get; private set; }

    public int QuestionPosition { get; private set; }

    public Guid VersionId { get; private set; }

    public Guid[] OptionOrder { get; private set; } = [];

    public Guid[]? SelectedOptionIds { get; private set; }

    public bool? IsCorrect { get; private set; }
}

/// <summary>The test limits (L6.1): 1–100 questions, 1–600 minutes, 1–10 attempts; texts as for quizzes.</summary>
public static class TestRules
{
    public const int MaxQuestions = 100;
    public const int MaxDurationMinutes = 600;
    public const int MaxAttempts = 10;
}
