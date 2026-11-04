namespace LearningPlatform.Application.Common.Localization;

/// <summary>
/// Languages that have interface resources (Master Instruction Part 21). Which one is the platform
/// default is a platform setting, never decided here. Adding a language means adding its resources
/// and a <c>platform.languages</c> row.
/// </summary>
public static class SupportedLanguages
{
    public const string Bangla = "bn";
    public const string English = "en";

    /// <summary>Supported languages with their names, in display order.</summary>
    public static IReadOnlyList<LanguageInfo> All { get; } =
    [
        new(Bangla, "Bangla", "বাংলা"),
        new(English, "English", "English"),
    ];

    public static bool IsSupported(string? code) =>
        code is not null && All.Any(language => language.Code == code);
}

/// <summary>A language as presented to clients.</summary>
public sealed record LanguageInfo(string Code, string EnglishName, string NativeName);
