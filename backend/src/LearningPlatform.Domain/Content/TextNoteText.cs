using System.Text;

namespace LearningPlatform.Domain.Content;

/// <summary>
/// The text rules of a <see cref="ContentType.TextNote"/> translation (C0, owner decision 4): a title and a Markdown
/// body per content language, trimmed and normalized to Unicode NFC, with at least one non-whitespace character.
/// Lengths count characters. The Markdown is stored as written; it is only ever rendered by a safe renderer that
/// ignores raw HTML (decision C4), so nothing is stripped here.
/// </summary>
public static class TextNoteText
{
    public const int LanguageCodeMaxLength = 10;
    public const int TitleMaxLength = 200;
    public const int BodyMaxLength = 50_000;
    public const int DecisionTextMaxLength = 2000;

    /// <summary>The normalized title, or <c>null</c> when it is empty, blank or too long.</summary>
    public static string? NormalizeTitle(string? title) => Normalize(title, TitleMaxLength);

    /// <summary>The normalized body (trimmed at both ends; line breaks and spacing inside are kept), or <c>null</c> when it is empty, blank or too long.</summary>
    public static string? NormalizeBody(string? body) => Normalize(body, BodyMaxLength);

    /// <summary>A normalized decision or withdrawal text, or <c>null</c> when it is empty, blank or too long.</summary>
    public static string? NormalizeDecisionText(string? text) => Normalize(text, DecisionTextMaxLength);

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
