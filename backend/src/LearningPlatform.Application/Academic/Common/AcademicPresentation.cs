using System.Globalization;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Domain.Academic;

namespace LearningPlatform.Application.Academic.Common;

/// <summary>The languages a request works with: the interface language, the platform default and the enabled ones.</summary>
public sealed record AcademicLanguageContext(string InterfaceLanguage, string PlatformDefault, IReadOnlyList<string> EnabledLanguages)
{
    public bool IsEnabled(string? languageCode) =>
        languageCode is not null && EnabledLanguages.Contains(languageCode, StringComparer.Ordinal);
}

/// <summary>Reads the language context of the current request (request culture and platform settings).</summary>
public sealed class AcademicLanguageContextProvider(ILocalizationSettingsReader settings)
{
    public async Task<AcademicLanguageContext> GetAsync(CancellationToken cancellationToken = default)
    {
        var current = await settings.GetAsync(cancellationToken);
        var enabled = current.Languages.Select(language => language.Code).ToArray();

        // The request localization has already resolved the interface language (bn or en) into the UI culture.
        var requested = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var interfaceLanguage = enabled.Contains(requested, StringComparer.Ordinal) ? requested : current.DefaultLanguage;
        return new AcademicLanguageContext(interfaceLanguage, current.DefaultLanguage, enabled);
    }
}

/// <summary>
/// Content-language rules of the academic structure (L1-B §5, decision B3). Content translation is separate from the
/// interface language; English translations of Bangla Version content are optional.
/// </summary>
public static class AcademicLanguages
{
    /// <summary>The languages required to publish: the edition's primary language and the platform default.</summary>
    public static IReadOnlyList<string> Required(string editionPrimaryLanguage, string platformDefault) =>
        new[] { editionPrimaryLanguage, platformDefault }.Distinct(StringComparer.Ordinal).ToArray();

    /// <summary>
    /// The translation to show an administrator: interface language, then platform default, then the edition's
    /// primary language, then any (in language order). Never a translation of another item. <c>null</c> without any.
    /// </summary>
    public static TranslationRow? DisplayTranslation(
        IReadOnlyList<TranslationRow> translations, AcademicLanguageContext context, string editionPrimaryLanguage)
    {
        foreach (var language in new[] { context.InterfaceLanguage, context.PlatformDefault, editionPrimaryLanguage })
        {
            var match = translations.FirstOrDefault(translation => translation.LanguageCode == language);
            if (match is not null)
            {
                return match;
            }
        }

        return translations.OrderBy(translation => translation.LanguageCode, StringComparer.Ordinal).FirstOrDefault();
    }
}

/// <summary>The opaque version strings of the API: PostgreSQL's <c>xmin</c> as a decimal number.</summary>
public static class AcademicVersion
{
    public static string Format(uint version) => version.ToString(CultureInfo.InvariantCulture);

    public static bool TryParse(string? value, out uint version) =>
        uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out version);

    public static bool IsValid(string? value) => TryParse(value, out _);

    /// <summary>Whether the client's version is the item's current one.</summary>
    public static bool Matches(string? value, uint current) => TryParse(value, out var parsed) && parsed == current;
}

/// <summary>Maps subject rows to the admin API responses.</summary>
public static class SubjectResponses
{
    public static AcademicNodeSummaryResponse ToSummary(SubjectRow row, AcademicLanguageContext context)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(context);
        var languages = row.Translations.Select(translation => translation.LanguageCode).Order(StringComparer.Ordinal).ToArray();
        var display = AcademicLanguages.DisplayTranslation(row.Translations, context, row.EditionPrimaryLanguage);
        var required = AcademicLanguages.Required(row.EditionPrimaryLanguage, context.PlatformDefault);

        return new AcademicNodeSummaryResponse(
            row.Id,
            nameof(AcademicNodeKind.Subject),
            ParentId: null,
            row.ClassId,
            row.EditionId,
            row.Code,
            row.Groups.Order().Select(group => group.ToString()).ToArray(),
            row.DisplayOrder,
            row.Status.ToString(),
            row.Status == NodeStatus.Published ? AcademicVisibility.Visible : AcademicVisibility.NotPublished,
            display?.Name,
            display?.LanguageCode,
            display is not null && display.LanguageCode != context.InterfaceLanguage,
            languages,
            context.EnabledLanguages.Where(language => !languages.Contains(language, StringComparer.Ordinal)).ToArray(),
            required.Where(language => !languages.Contains(language, StringComparer.Ordinal)).ToArray(),
            row.ChildCount,
            AcademicVersion.Format(row.Version),
            row.CreatedAt,
            row.UpdatedAt);
    }

    public static AcademicNodeDetailResponse ToDetail(SubjectRow row, AcademicLanguageContext context) =>
        new(
            ToSummary(row, context),
            row.Translations
                .OrderBy(translation => translation.LanguageCode, StringComparer.Ordinal)
                .Select(translation => new AcademicTranslationResponse(
                    translation.LanguageCode, translation.Name, translation.Description, AcademicVersion.Format(translation.Version)))
                .ToArray(),
            row.PublishedAt,
            row.FirstPublishedAt,
            Ancestors: []);
}

/// <summary>Whether students would see an item (once student browsing exists, after S4).</summary>
public static class AcademicVisibility
{
    public const string Visible = "Visible";
    public const string HiddenByAncestor = "HiddenByAncestor";
    public const string NotPublished = "NotPublished";
}
