using FluentValidation;
using LearningPlatform.Application.Academic.Common;
using LearningPlatform.Application.Academic.Subjects;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Domain.Academic;

namespace LearningPlatform.Application.Academic.Hierarchy;

/// <summary>
/// The enabled-language rule shared by every academic request (L1.2b, review L3/L4): a language in a route, a
/// <c>missingLanguage</c> filter or a new translation must be an enabled platform language. Violations are the
/// standard <c>400 validation.failed</c> with an <c>errors</c> map keyed by the camelCase field name.
/// </summary>
internal static class AcademicLanguageRules
{
    public static async Task<bool> IsEnabledAsync(ILocalizationSettingsReader settings, string? code, CancellationToken cancellationToken) =>
        code is not null && (await settings.GetAsync(cancellationToken)).Languages.Any(language => language.Code == code);

    /// <summary>One or more translations: distinct, enabled languages, valid names and descriptions.</summary>
    public static void Translations<T>(AbstractValidator<T> validator, Func<T, IReadOnlyList<AcademicTranslationInput>?> translations, ILocalizationSettingsReader settings)
    {
        validator.RuleFor(request => translations(request)).NotEmpty().OverridePropertyName("translations");
        validator.When(request => translations(request) is { Count: > 0 }, () =>
        {
            validator.RuleFor(request => translations(request)!)
                .Must(items => items.All(item => item is not null)
                    && items.Select(item => item.LanguageCode).Distinct(StringComparer.Ordinal).Count() == items.Count)
                .OverridePropertyName("translations")
                .DependentRules(() =>
                {
                    validator.RuleForEach(request => translations(request)!).ChildRules(translation =>
                    {
                        translation.RuleFor(item => item.LanguageCode)
                            .NotEmpty()
                            .MaximumLength(AcademicRules.LanguageCodeMaxLength)
                            .MustAsync((code, token) => IsEnabledAsync(settings, code, token));
                        translation.RuleFor(item => item.Name).Must(AcademicRules.IsName);
                        translation.RuleFor(item => item.Description).Must(AcademicRules.IsDescription);
                    }).OverridePropertyName("translations");
                });
        });
    }
}

/// <summary>The language of a translation route must be an enabled language (not a handler-raised error).</summary>
internal sealed class AcademicLanguageRouteValidator : AbstractValidator<AcademicLanguageRoute>
{
    public AcademicLanguageRouteValidator(ILocalizationSettingsReader settings) =>
        RuleFor(route => route.LanguageCode)
            .NotEmpty()
            .MaximumLength(AcademicRules.LanguageCodeMaxLength)
            .MustAsync((code, token) => AcademicLanguageRules.IsEnabledAsync(settings, code, token));
}

internal sealed class AcademicNodeListRequestValidator : AbstractValidator<AcademicNodeListRequest>
{
    public AcademicNodeListRequestValidator(ILocalizationSettingsReader settings)
    {
        AcademicRules.Paging(this, request => request.Page, request => request.PageSize);
        RuleFor(request => request.Status).Must(AcademicRules.IsStatus).When(request => request.Status is not null);
        RuleFor(request => request.MissingLanguage)
            .MustAsync((code, token) => AcademicLanguageRules.IsEnabledAsync(settings, code, token))
            .When(request => request.MissingLanguage is not null);
    }
}

internal sealed class CreateAcademicNodeRequestValidator : AbstractValidator<CreateAcademicNodeRequest>
{
    public CreateAcademicNodeRequestValidator(ILocalizationSettingsReader settings) =>
        AcademicLanguageRules.Translations(this, request => request.Translations, settings);
}

internal sealed class ReorderAcademicNodesRequestValidator : AbstractValidator<ReorderAcademicNodesRequest>
{
    public ReorderAcademicNodesRequestValidator()
    {
        RuleFor(request => request.Items).NotEmpty();
        When(request => request.Items is { Count: > 0 }, () =>
        {
            RuleFor(request => request.Items)
                .Must(items => items.Count <= AcademicNode.MaxChildren
                    && items.All(item => item is not null && item.Id != Guid.Empty && AcademicVersion.IsValid(item.Version))
                    && items.Select(item => item.Id).Distinct().Count() == items.Count);
        });
    }
}
