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

    /// <summary>
    /// The generation token of the Student academic browsing cache (C.1b; JSON string holding a random GUID). Replaced
    /// inside every academic write transaction and at API startup; a missing row is created on first read. It is the
    /// durable source of the cache's invalidation: Redis keys include it, so a new token makes every older entry
    /// unreachable. Never a business value.
    /// </summary>
    public const string StudentAcademicCacheGeneration = "academic.student_cache_generation";
}
