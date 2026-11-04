namespace LearningPlatform.Domain.Platform;

/// <summary>
/// Keys of <see cref="PlatformSetting"/> rows.
/// </summary>
public static class PlatformSettingKeys
{
    /// <summary>
    /// The platform default language code (JSON string, e.g. <c>"bn"</c>). Seeded once from
    /// configuration (<c>Localization:DefaultLanguage</c>); changed later by SuperAdmin.
    /// </summary>
    public const string DefaultLanguage = "localization.default_language";
}
