using System.Text.Json;
using LearningPlatform.Application.Common.Localization;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Domain.Platform;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LearningPlatform.Infrastructure.Platform.Localization;

/// <summary>
/// Configuration for localization settings (section <c>Localization</c>).
/// </summary>
/// <param name="DefaultLanguage">
/// <c>Localization:DefaultLanguage</c>. Seeds the platform setting once, and is the fallback while the
/// database cannot be read. It is never used once the setting exists and is readable.
/// </param>
/// <param name="RefreshInterval">How often the settings are re-read from the database (<c>Localization:RefreshIntervalSeconds</c>, default 60).</param>
public sealed record LocalizationConfiguration(string DefaultLanguage, TimeSpan RefreshInterval);

/// <summary>
/// Holds the current localization settings in memory, so request localization never waits for the
/// database. <see cref="RefreshAsync"/> (run by <see cref="LocalizationSettingsRefreshService"/>)
/// seeds the default-language setting if it is missing and re-reads the settings; on failure the
/// last good values (initially the configured fallback) are kept.
/// </summary>
public sealed class LocalizationSettingsStore(
    IServiceScopeFactory scopeFactory,
    LocalizationConfiguration configuration,
    TimeProvider timeProvider,
    ILogger<LocalizationSettingsStore> logger) : ILocalizationSettingsReader
{
    private volatile LocalizationSettings _current = new(
        configuration.DefaultLanguage,
        SupportedLanguages.All);

    public Task<LocalizationSettings> GetAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_current);

    /// <summary>
    /// Seeds the default-language setting when missing (idempotent) and reloads the settings.
    /// Returns <c>false</c> when the database could not be read; the previous settings stay in use.
    /// </summary>
    public async Task<bool> RefreshAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            await SeedDefaultLanguageIfMissingAsync(db, cancellationToken);

            var languages = await db.Set<Language>()
                .AsNoTracking()
                .Where(language => language.IsEnabled)
                .OrderBy(language => language.SortOrder)
                .Select(language => new LanguageInfo(language.Code, language.EnglishName, language.NativeName))
                .ToListAsync(cancellationToken);

            var storedValue = await db.Set<PlatformSetting>()
                .AsNoTracking()
                .Where(setting => setting.Key == PlatformSettingKeys.DefaultLanguage)
                .Select(setting => setting.Value)
                .FirstOrDefaultAsync(cancellationToken);

            _current = Build(languages, ParseLanguageCode(storedValue));
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Localization settings could not be loaded; keeping default language {DefaultLanguage}", _current.DefaultLanguage);
            return false;
        }
    }

    private Task<int> SeedDefaultLanguageIfMissingAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(configuration.DefaultLanguage);
        var now = timeProvider.GetUtcNow();

        // Atomic across instances: only the first insert wins; an existing value is never changed.
        return db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO platform.settings (key, value, updated_at, updated_by)
            VALUES ({PlatformSettingKeys.DefaultLanguage}, CAST({json} AS jsonb), {now}, NULL)
            ON CONFLICT (key) DO NOTHING
            """,
            cancellationToken);
    }

    private LocalizationSettings Build(IReadOnlyList<LanguageInfo> enabledLanguages, string? storedDefault)
    {
        // Only languages that also have interface resources can be offered.
        var languages = enabledLanguages.Where(language => SupportedLanguages.IsSupported(language.Code)).ToList();

        var defaultLanguage = storedDefault;
        if (defaultLanguage is null || !languages.Any(language => language.Code == defaultLanguage))
        {
            logger.LogWarning(
                "Stored default language {StoredDefault} is missing, unsupported or disabled; using {ConfiguredDefault}",
                storedDefault,
                configuration.DefaultLanguage);
            defaultLanguage = configuration.DefaultLanguage;
        }

        if (!languages.Any(language => language.Code == defaultLanguage))
        {
            languages.Add(SupportedLanguages.All.First(language => language.Code == defaultLanguage));
        }

        return new LocalizationSettings(defaultLanguage, languages);
    }

    private static string? ParseLanguageCode(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<string>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
