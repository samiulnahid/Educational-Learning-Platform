using System.Text;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Domain.Assessment;

// L5 practice quizzes (owner decisions OB-41, OB-42 and quiz access, 2026-12-14). Mapped rows of the assessment schema,
// read without tracking; every write is an explicit statement in Infrastructure, and the database enforces the
// invariants (an attempt's questions are fixed when it starts; its answers are written once, when it is submitted; a
// submitted attempt never changes; nothing is deleted).

/// <summary>Draft quizzes are edited; Published ones are offered to Students; Archived is final. Stored as text.</summary>
public enum QuizStatus
{
    Draft,
    Published,
    Archived,
}

/// <summary>An attempt is InProgress until it is submitted (graded once, final). Stored as text.</summary>
public enum QuizAttemptStatus
{
    InProgress,
    Submitted,
}

/// <summary>A practice quiz: rules that pick published questions at or below its academic anchor.</summary>
public sealed class Quiz
{
    private Quiz()
    {
    }

    public Guid Id { get; private set; }

    public Guid ClassId { get; private set; }

    public ContentAnchorKind AnchorKind { get; private set; }

    public Guid? SubjectId { get; private set; }

    public Guid? ChapterId { get; private set; }

    public Guid? TopicId { get; private set; }

    public Guid? SubtopicId { get; private set; }

    public QuizStatus Status { get; private set; }

    /// <summary>A free preview (C.2 rules): Students with approved class access may take it without a subscription.</summary>
    public bool IsPreview { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? UpdatedAt { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    /// <summary>
    /// Who approved the current publication (Draft → Published): never its author (reviewer ≠ author, SuperAdmin
    /// included; the database checks it). Set exactly while the quiz is Published: unpublish and archive clear it, so a
    /// republish records a newly assigned reviewer. Earlier approvals stay in the audit log.
    /// </summary>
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

/// <summary>The title and optional description of a quiz in one content language.</summary>
public sealed class QuizTranslation
{
    private QuizTranslation()
    {
    }

    public Guid QuizId { get; private set; }

    public string LanguageCode { get; private set; } = null!;

    public string Title { get; private set; } = null!;

    public string? Description { get; private set; }
}

/// <summary>One selection rule: <see cref="QuestionCount"/> questions of a difficulty (any when <c>null</c>).</summary>
public sealed class QuizRule
{
    private QuizRule()
    {
    }

    public Guid QuizId { get; private set; }

    public int Position { get; private set; }

    public QuestionDifficulty? Difficulty { get; private set; }

    public int QuestionCount { get; private set; }
}

/// <summary>One Student's attempt at a quiz: the questions are fixed when it starts and graded once on submission.</summary>
public sealed class QuizAttempt
{
    private QuizAttempt()
    {
    }

    public Guid Id { get; private set; }

    public Guid QuizId { get; private set; }

    public Guid StudentId { get; private set; }

    public Guid ClassId { get; private set; }

    public QuizAttemptStatus Status { get; private set; }

    public int QuestionCount { get; private set; }

    public int? CorrectCount { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? SubmittedAt { get; private set; }
}

/// <summary>
/// A question of an attempt: the exact question version (OB-42: never re-graded), the option order shown (shuffled per
/// attempt) and, once submitted, the selected options and the grade.
/// </summary>
public sealed class QuizAttemptQuestion
{
    private QuizAttemptQuestion()
    {
    }

    public Guid AttemptId { get; private set; }

    public int Position { get; private set; }

    public Guid ItemId { get; private set; }

    public Guid VersionId { get; private set; }

    public Guid[] OptionOrder { get; private set; } = [];

    public Guid[]? SelectedOptionIds { get; private set; }

    public bool? IsCorrect { get; private set; }
}

/// <summary>The quiz rules (L5): 1–10 rules of 1–50 questions, at most 100 questions; titles up to 200, descriptions up to 2,000 characters.</summary>
public static class QuizRules
{
    public const int MaxRules = 10;
    public const int MaxQuestionsPerRule = 50;
    public const int MaxQuestions = 100;
    public const int TitleMaxLength = 200;
    public const int DescriptionMaxLength = 2000;

    public static string? NormalizeTitle(string? title) => Normalize(title, TitleMaxLength);

    public static string? NormalizeDescription(string? description) => Normalize(description, DescriptionMaxLength);

    private static string? Normalize(string? value, int maxLength)
    {
        if (value is null)
        {
            return null;
        }

        var normalized = value.Trim().Normalize(NormalizationForm.FormC);
        return normalized.Length == 0 || normalized.Length > maxLength || string.IsNullOrWhiteSpace(normalized) ? null : normalized;
    }
}
