namespace LearningPlatform.Contracts.Identity;

/// <param name="Language">An enabled language code (<c>bn</c>, <c>en</c>), or <c>null</c> to follow the platform default.</param>
public sealed record UpdateLanguageRequest(string? Language);

/// <param name="PreferredLanguage">The stored preference, or <c>null</c> when it follows the platform default.</param>
/// <param name="EffectiveLanguage">The language the interface uses for this user now.</param>
public sealed record LanguagePreferenceResponse(string? PreferredLanguage, string EffectiveLanguage);
