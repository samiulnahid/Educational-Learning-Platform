using LearningPlatform.Application.Common.Localization;

namespace LearningPlatform.Application.Platform.Localization;

/// <summary>
/// Current localization settings: the platform default language and the enabled languages.
/// Implementations must be cheap to call on every request and must never fail: when the database
/// is unavailable they return the configured fallback.
/// </summary>
public interface ILocalizationSettingsReader
{
    Task<LocalizationSettings> GetAsync(CancellationToken cancellationToken = default);
}

/// <param name="DefaultLanguage">Platform default language code.</param>
/// <param name="Languages">Enabled languages, in display order; always contains <paramref name="DefaultLanguage"/>.</param>
public sealed record LocalizationSettings(string DefaultLanguage, IReadOnlyList<LanguageInfo> Languages);
