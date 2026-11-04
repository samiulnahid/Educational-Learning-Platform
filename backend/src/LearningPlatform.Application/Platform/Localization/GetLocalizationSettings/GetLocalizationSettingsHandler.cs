using LearningPlatform.Contracts.Platform;

namespace LearningPlatform.Application.Platform.Localization.GetLocalizationSettings;

/// <summary>
/// Returns the platform default language and the enabled languages (public, used by the frontend
/// to choose the language when the visitor has no preference).
/// </summary>
public sealed class GetLocalizationSettingsHandler(ILocalizationSettingsReader reader)
{
    public async Task<LocalizationSettingsResponse> HandleAsync(CancellationToken cancellationToken)
    {
        var settings = await reader.GetAsync(cancellationToken);

        return new LocalizationSettingsResponse(
            settings.DefaultLanguage,
            settings.Languages
                .Select(language => new LanguageResponse(language.Code, language.EnglishName, language.NativeName))
                .ToList());
    }
}
