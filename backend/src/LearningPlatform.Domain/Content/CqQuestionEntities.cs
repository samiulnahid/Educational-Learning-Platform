using System.Text;

namespace LearningPlatform.Domain.Content;

// L6.2 CQ authoring: the version-scoped data of a CqQuestion item. As for an MCQ question, every row belongs to exactly
// one version and changes only while that version is a Draft (database triggers), so a submitted version's model
// answers and marks never change. The prompts and the answers are separate tables: the model answers and marking
// guides are admin-only, and a later Student-facing read of the prompts never touches them.

/// <summary>One sub-question of a CQ version, in display position order, with its whole-number marks.</summary>
public sealed class CqPart
{
    private CqPart()
    {
    }

    public Guid Id { get; private set; }

    public Guid VersionId { get; private set; }

    public int Position { get; private set; }

    public int Marks { get; private set; }
}

/// <summary>The prompt of one sub-question in one content language.</summary>
public sealed class CqPartPrompt
{
    private CqPartPrompt()
    {
    }

    public Guid PartId { get; private set; }

    public Guid VersionId { get; private set; }

    public string LanguageCode { get; private set; } = null!;

    public string Text { get; private set; } = null!;
}

/// <summary>
/// The model answer and the optional marking guide of one sub-question in one content language (admin only; never sent
/// to Students). At least one of the two is present.
/// </summary>
public sealed class CqPartAnswer
{
    private CqPartAnswer()
    {
    }

    public Guid PartId { get; private set; }

    public Guid VersionId { get; private set; }

    public string LanguageCode { get; private set; } = null!;

    public string? ModelAnswer { get; private set; }

    public string? MarkingGuide { get; private set; }
}

/// <summary>
/// The rules of a CQ question (L6.2; owner decision L6-D11, 2026-12-15): 1–10 sub-questions, each with whole-number
/// marks from 1 to 20; a prompt (up to 2,000 characters) and a model answer (up to 10,000) in the platform default
/// language at submit; an optional marking guide (up to 5,000). Texts are trimmed and NFC-normalized.
/// </summary>
public static class CqRules
{
    public const int MinParts = 1;
    public const int MaxParts = 10;
    public const int MinMarks = 1;
    public const int MaxMarks = 20;
    public const int PromptMaxLength = 2000;
    public const int ModelAnswerMaxLength = 10000;
    public const int MarkingGuideMaxLength = 5000;

    public static bool IsValidMarks(int marks) => marks is >= MinMarks and <= MaxMarks;

    public static string? NormalizePrompt(string? text) => Normalize(text, PromptMaxLength);

    public static string? NormalizeModelAnswer(string? text) => Normalize(text, ModelAnswerMaxLength);

    public static string? NormalizeMarkingGuide(string? text) => Normalize(text, MarkingGuideMaxLength);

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
