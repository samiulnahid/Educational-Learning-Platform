using System.Text;

namespace LearningPlatform.Domain.Assessment;

// L6.3 CQ answering and manual grading in timed tests (owner decisions L6-D12, L6-D13 and L6-D16–L6-D20, 2026-12-15).
// Mapped rows of the assessment schema, read without tracking; every write is an explicit statement in Infrastructure,
// and the database enforces the invariants (answers change only while the attempt is InProgress; marks only after it
// finished, by its assigned grader, never the CQ's author, within 0..the part's marks, and never after the test's results
// are released; nothing is deleted).

/// <summary>
/// One CQ sub-question of a test attempt: the Student's typed answer (plain text, autosaved while InProgress) and its
/// grade (whole marks from 0 to <see cref="MaxMarks"/>, an optional comment, by the attempt's assigned grader). The marks
/// and part position are copied from the pinned CQ version when the attempt starts.
/// </summary>
public sealed class TestAttemptCqPart
{
    private TestAttemptCqPart()
    {
    }

    public Guid AttemptId { get; private set; }

    /// <summary>The attempt question (its position in the Student's order) this part belongs to.</summary>
    public int Position { get; private set; }

    public Guid PartId { get; private set; }

    public Guid VersionId { get; private set; }

    public int PartPosition { get; private set; }

    public int MaxMarks { get; private set; }

    public string? AnswerText { get; private set; }

    public DateTimeOffset? AnsweredAt { get; private set; }

    public int? Marks { get; private set; }

    public string? Comment { get; private set; }

    public Guid? GradedBy { get; private set; }

    public DateTimeOffset? GradedAt { get; private set; }
}

/// <summary>The one grader assigned to a finished attempt with CQs (blind: the grader never sees the Student).</summary>
public sealed class TestAttemptGrader
{
    private TestAttemptGrader()
    {
    }

    public Guid AttemptId { get; private set; }

    /// <summary>The assigned grader; <c>null</c> once unassigned (another grader may then claim the attempt).</summary>
    public Guid? GraderId { get; private set; }

    public DateTimeOffset ChangedAt { get; private set; }

    public uint Version { get; private set; }
}

/// <summary>The explicit release of the results of a test with CQs (once, final; only when every CQ answer is graded).</summary>
public sealed class TestResultRelease
{
    private TestResultRelease()
    {
    }

    public Guid TestId { get; private set; }

    public Guid ReleasedBy { get; private set; }

    public DateTimeOffset ReleasedAt { get; private set; }
}

/// <summary>
/// The L6.3 limits: an answer is plain text of up to 5,000 characters (L6-D12); a grade is whole marks from 0 to the
/// part's marks with an optional comment of up to 2,000 characters (L6-D13). Texts are trimmed and NFC-normalized; an
/// empty answer clears it.
/// </summary>
public static class CqAnswerRules
{
    public const int AnswerMaxLength = 5000;
    public const int CommentMaxLength = 2000;

    /// <summary>The stored answer, <c>null</c> for an empty one (cleared); <paramref name="invalid"/> when too long or not storable.</summary>
    public static string? NormalizeAnswer(string? text, out bool invalid) => Normalize(text, AnswerMaxLength, out invalid);

    /// <summary>The stored comment, <c>null</c> for none; <paramref name="invalid"/> when too long or not storable.</summary>
    public static string? NormalizeComment(string? text, out bool invalid) => Normalize(text, CommentMaxLength, out invalid);

    public static bool IsValidMarks(int marks, int maxMarks) => marks >= 0 && marks <= maxMarks;

    private static string? Normalize(string? value, int maxLength, out bool invalid)
    {
        invalid = false;
        if (value is null)
        {
            return null;
        }

        var normalized = value.Trim().Normalize(NormalizationForm.FormC);
        if (normalized.Length == 0 || string.IsNullOrWhiteSpace(normalized))
        {
            return null;
        }

        // Too long, or a NUL character (PostgreSQL text cannot store it).
        if (normalized.Length > maxLength || normalized.Contains('\0', StringComparison.Ordinal))
        {
            invalid = true;
            return null;
        }

        return normalized;
    }
}
