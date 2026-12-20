namespace LearningPlatform.Domain.Assessment;

/// <summary>
/// L8a: a Student's revision practice of their own MCQ mistakes in one class. The questions (the exact mistaken question
/// versions) are fixed when it starts and graded once on submission, like a practice quiz attempt; at most one is
/// InProgress per Student and class. Writes are explicit SQL; the database keeps a Submitted attempt final.
/// </summary>
public sealed class RevisionAttempt
{
    private RevisionAttempt()
    {
    }

    public Guid Id { get; private set; }

    public Guid StudentId { get; private set; }

    public Guid ClassId { get; private set; }

    public QuizAttemptStatus Status { get; private set; }

    public int QuestionCount { get; private set; }

    public int? CorrectCount { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? SubmittedAt { get; private set; }
}

/// <summary>
/// A question of a revision attempt: the mistaken question version, the option order shown (shuffled per attempt) and,
/// once submitted, the selected options and the grade.
/// </summary>
public sealed class RevisionAttemptQuestion
{
    private RevisionAttemptQuestion()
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

/// <summary>The revision limits (L8a): 1–50 questions per revision attempt (the per-rule limit of a practice quiz).</summary>
public static class RevisionRules
{
    public const int MaxQuestions = QuizRules.MaxQuestionsPerRule;
}
