namespace LearningPlatform.Domain.Platform;

/// <summary>
/// A language the platform can present (interface and content). Identified by its BCP 47 code
/// (<c>bn</c>, <c>en</c>). Reference data seeded by migration; the code never changes.
/// </summary>
public sealed class Language
{
    public const int CodeMaxLength = 10;
    public const int NameMaxLength = 50;

    private Language()
    {
    }

    public Language(string code, string englishName, string nativeName, int sortOrder, bool isEnabled)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(englishName);
        ArgumentException.ThrowIfNullOrWhiteSpace(nativeName);

        Code = code;
        EnglishName = englishName;
        NativeName = nativeName;
        SortOrder = sortOrder;
        IsEnabled = isEnabled;
    }

    public string Code { get; private set; } = null!;

    public string EnglishName { get; private set; } = null!;

    /// <summary>The language's own name, e.g. <c>বাংলা</c>.</summary>
    public string NativeName { get; private set; } = null!;

    public int SortOrder { get; private set; }

    public bool IsEnabled { get; private set; }
}
