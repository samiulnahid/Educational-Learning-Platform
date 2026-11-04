namespace LearningPlatform.Contracts.Platform;

/// <summary>
/// Platform localization settings.
/// </summary>
/// <param name="DefaultLanguage">Platform default language code (<c>bn</c> or <c>en</c>), used when the visitor has no preference.</param>
/// <param name="Languages">Enabled languages, in display order.</param>
public sealed record LocalizationSettingsResponse(string DefaultLanguage, IReadOnlyList<LanguageResponse> Languages);

/// <summary>
/// A language the platform can be used in.
/// </summary>
/// <param name="Code">BCP 47 code, e.g. <c>bn</c>.</param>
/// <param name="EnglishName">Name in English, e.g. <c>Bangla</c>.</param>
/// <param name="NativeName">Name in the language itself, e.g. <c>বাংলা</c>.</param>
public sealed record LanguageResponse(string Code, string EnglishName, string NativeName);
