using System.Text;

namespace LearningPlatform.Domain.StudentTools;

/// <summary>
/// L9a: what a bookmark points at. Each kind has its own foreign-key column (an exclusive arc with real foreign keys, never
/// a polymorphic id): a lesson (an L2/L3 content item), a practice quiz (L5) or a test (L6). Stored as text.
/// </summary>
public enum BookmarkTargetKind
{
    Lesson,
    Quiz,
    Test,
}

/// <summary>
/// L9a: a Student's bookmark of one lesson, practice quiz or test of a class they could see when they added it. A pointer
/// only: opening the target keeps every existing access check. Added once (unique per Student and target), removed by the
/// Student (a hard delete). Writes are explicit SQL; the database keeps the target and class consistent.
/// </summary>
public sealed class Bookmark
{
    private Bookmark()
    {
    }

    public Guid Id { get; private set; }

    public Guid StudentId { get; private set; }

    public BookmarkTargetKind TargetKind { get; private set; }

    public Guid? ContentItemId { get; private set; }

    public Guid? QuizId { get; private set; }

    public Guid? TestId { get; private set; }

    public Guid ClassId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}

/// <summary>
/// L9a: a Student's private plain-text note on one lesson (one per Student and lesson). Only its owner reads or changes it;
/// no staff path exists. Updated with optimistic concurrency (<see cref="Version"/> grows by one per change) and deleted
/// for good by the Student. The text is never logged, audited or reported.
/// </summary>
public sealed class StudentNote
{
    private StudentNote()
    {
    }

    public Guid Id { get; private set; }

    public Guid StudentId { get; private set; }

    public Guid ContentItemId { get; private set; }

    public Guid ClassId { get; private set; }

    public string Body { get; private set; } = string.Empty;

    public int Version { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }
}

/// <summary>The L9a limits (owner decisions, 2026-12-22) and the note text rule.</summary>
public static class StudentToolRules
{
    public const int MaxBookmarksPerStudent = 1000;

    public const int MaxNotesPerStudent = 1000;

    /// <summary>The longest note, in UTF-16 code units after trimming and NFC normalization (the database checks code points, never stricter).</summary>
    public const int NoteMaxLength = 5000;

    /// <summary>
    /// The stored note: trimmed and NFC-normalized plain text. <c>null</c> when it is empty, too long or not storable (a NUL
    /// character): a note always has text; deleting it is a separate request.
    /// </summary>
    public static string? NormalizeNote(string? text)
    {
        if (text is null || !IsWellFormed(text))
        {
            return null;
        }

        string normalized;
        try
        {
            normalized = text.Trim().Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            // Not normalizable: not storable as text.
            return null;
        }

        return normalized.Length == 0 || normalized.Length > NoteMaxLength || normalized.Contains('\0', StringComparison.Ordinal)
            ? null
            : normalized;
    }

    /// <summary>Whether the text is valid UTF-16 (no unpaired surrogate, which PostgreSQL's UTF-8 cannot store).</summary>
    private static bool IsWellFormed(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(text[i]))
            {
                return false;
            }
        }

        return true;
    }
}
