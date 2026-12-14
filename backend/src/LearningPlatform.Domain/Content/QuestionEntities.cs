using System.Text;
using System.Text.RegularExpressions;

namespace LearningPlatform.Domain.Content;

// L4 question bank: the version-scoped data of an McqQuestion item. Like a version's translations, every row belongs to
// exactly one version and changes only while that version is a Draft (database triggers); a submitted version is
// immutable, so a quiz attempt that pins a version always grades against the same key.

/// <summary>The difficulty and tags of a question version.</summary>
public sealed class QuestionDetail
{
    private QuestionDetail()
    {
    }

    public Guid VersionId { get; private set; }

    public QuestionDifficulty Difficulty { get; private set; }

    public string[] Tags { get; private set; } = [];

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? UpdatedAt { get; private set; }
}

/// <summary>One answer option of a question version, in display position order; <see cref="IsCorrect"/> is the key.</summary>
public sealed class QuestionOption
{
    private QuestionOption()
    {
    }

    public Guid Id { get; private set; }

    public Guid VersionId { get; private set; }

    public int Position { get; private set; }

    public bool IsCorrect { get; private set; }
}

/// <summary>The text of one option in one content language.</summary>
public sealed class QuestionOptionTranslation
{
    private QuestionOptionTranslation()
    {
    }

    public Guid OptionId { get; private set; }

    public Guid VersionId { get; private set; }

    public string LanguageCode { get; private set; } = null!;

    public string Text { get; private set; } = null!;
}

/// <summary>The explanation of a question version in one content language (shown to Students only after submitting).</summary>
public sealed class QuestionExplanation
{
    private QuestionExplanation()
    {
    }

    public Guid VersionId { get; private set; }

    public string LanguageCode { get; private set; } = null!;

    public string Text { get; private set; } = null!;
}

/// <summary>
/// The rules of an MCQ question (L4; owner decision 4, 2026-12-14: single or multiple correct options): 2–8 options, at
/// least one correct; option texts up to 1,000 and explanations up to 5,000 characters; up to 10 tags of 1–40 characters
/// (lower case letters, digits, spaces and hyphens after normalization). Texts are trimmed and NFC-normalized.
/// </summary>
public static partial class QuestionRules
{
    public const int MinOptions = 2;
    public const int MaxOptions = 8;
    public const int OptionTextMaxLength = 1000;
    public const int ExplanationMaxLength = 5000;
    public const int MaxTags = 10;
    public const int TagMaxLength = 40;

    public static string? NormalizeOptionText(string? text) => Normalize(text, OptionTextMaxLength);

    public static string? NormalizeExplanation(string? text) => Normalize(text, ExplanationMaxLength);

    /// <summary>A tag in its stored form (trimmed, NFC, lower case, inner whitespace collapsed), or <c>null</c> when invalid.</summary>
    public static string? NormalizeTag(string? tag)
    {
        var normalized = Normalize(tag, TagMaxLength);
        if (normalized is null)
        {
            return null;
        }

        normalized = Whitespace().Replace(normalized.ToLowerInvariant(), " ");
        return TagPattern().IsMatch(normalized) ? normalized : null;
    }

    /// <summary>
    /// OB-41 (2026-12-14): the key under which two question stems count as the same text: NFC, lower case, whitespace
    /// collapsed and trimmed. Only an exact key match is reported, and only as a warning; nothing is ever merged.
    /// </summary>
    public static string DuplicateKey(string stem)
    {
        ArgumentNullException.ThrowIfNull(stem);
        return Whitespace().Replace(stem.Normalize(NormalizationForm.FormC).ToLowerInvariant(), " ").Trim();
    }

    private static string? Normalize(string? value, int maxLength)
    {
        if (value is null)
        {
            return null;
        }

        var normalized = value.Trim().Normalize(NormalizationForm.FormC);
        return normalized.Length == 0 || normalized.Length > maxLength || string.IsNullOrWhiteSpace(normalized) ? null : normalized;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"^[\p{L}\p{M}\p{N}][\p{L}\p{M}\p{N} -]*$")]
    private static partial Regex TagPattern();
}
