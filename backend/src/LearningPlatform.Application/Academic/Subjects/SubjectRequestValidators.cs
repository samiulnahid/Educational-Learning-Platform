using FluentValidation;
using LearningPlatform.Application.Academic.Common;
using LearningPlatform.Application.Common.Paging;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Domain.Academic;

namespace LearningPlatform.Application.Academic.Subjects;

/// <summary>
/// Shape validation of the academic requests (L1-B §14; <c>400 validation.failed</c>). Messages are FluentValidation's
/// built-in, localized texts and never echo values. Business rules (groups only for Classes 9–12, unused codes,
/// lifecycle, versions matching the current item) are decided by the handlers.
/// </summary>
internal static class AcademicRules
{
    public const int MaxGroups = 3;
    public const int LanguageCodeMaxLength = AcademicTranslation.LanguageCodeMaxLength;

    public static bool IsGroup(string? value) => value is not null && Enum.GetNames<SubjectGroup>().Contains(value, StringComparer.Ordinal);

    public static bool IsStatus(string? value) => value is not null && Enum.GetNames<NodeStatus>().Contains(value, StringComparer.Ordinal);

    public static bool IsName(string? value) => value is not null && value.Trim().Length is > 0 and <= AcademicTranslation.NameMaxLength;

    public static bool IsDescription(string? value) => value is null || value.Trim().Length <= AcademicTranslation.DescriptionMaxLength;

    public static void Paging<T>(AbstractValidator<T> validator, Func<T, int> page, Func<T, int> pageSize)
    {
        validator.RuleFor(request => page(request)).InclusiveBetween(1, PagingLimits.MaxPage).OverridePropertyName("page");
        validator.RuleFor(request => pageSize(request)).InclusiveBetween(1, PagingLimits.MaxPageSize).OverridePropertyName("pageSize");
    }

    public static void Groups<T>(AbstractValidator<T> validator, Func<T, IReadOnlyList<string>?> groups)
    {
        validator.RuleFor(request => groups(request))
            .Must(values => values is null || (values.Count <= MaxGroups && values.All(IsGroup) && values.Distinct(StringComparer.Ordinal).Count() == values.Count))
            .OverridePropertyName("groups");
    }
}

internal sealed class AcademicPageRequestValidator : AbstractValidator<AcademicPageRequest>
{
    public AcademicPageRequestValidator() => AcademicRules.Paging(this, request => request.Page, request => request.PageSize);
}

internal sealed class ClassListRequestValidator : AbstractValidator<ClassListRequest>
{
    public ClassListRequestValidator() => AcademicRules.Paging(this, request => request.Page, request => request.PageSize);
}

internal sealed class SubjectListRequestValidator : AbstractValidator<SubjectListRequest>
{
    public SubjectListRequestValidator(ILocalizationSettingsReader settings)
    {
        AcademicRules.Paging(this, request => request.Page, request => request.PageSize);
        RuleFor(request => request.Status).Must(AcademicRules.IsStatus).When(request => request.Status is not null);
        RuleFor(request => request.Group).Must(AcademicRules.IsGroup).When(request => request.Group is not null);
        // L1.2b (review L4): an unknown language is refused instead of matching every subject.
        RuleFor(request => request.MissingLanguage)
            .MustAsync((code, token) => Hierarchy.AcademicLanguageRules.IsEnabledAsync(settings, code, token))
            .When(request => request.MissingLanguage is not null);
    }
}

internal sealed class CreateSubjectRequestValidator : AbstractValidator<CreateSubjectRequest>
{
    public CreateSubjectRequestValidator(ILocalizationSettingsReader settings)
    {
        RuleFor(request => request.EditionId).NotEmpty();
        RuleFor(request => request.Code).NotEmpty().Must(Subject.IsValidCode);
        AcademicRules.Groups(this, request => request.Groups);
        RuleFor(request => request.Translations).NotEmpty();
        When(request => request.Translations is { Count: > 0 }, () =>
        {
            RuleFor(request => request.Translations)
                .Must(translations => translations.All(translation => translation is not null)
                    && translations.Select(translation => translation.LanguageCode).Distinct(StringComparer.Ordinal).Count() == translations.Count)
                .DependentRules(() =>
                {
                    RuleForEach(request => request.Translations).ChildRules(translation =>
                    {
                        translation.RuleFor(item => item.LanguageCode)
                            .NotEmpty()
                            .MaximumLength(AcademicRules.LanguageCodeMaxLength)
                            .MustAsync(async (code, token) => (await settings.GetAsync(token)).Languages.Any(language => language.Code == code));
                        translation.RuleFor(item => item.Name).Must(AcademicRules.IsName);
                        translation.RuleFor(item => item.Description).Must(AcademicRules.IsDescription);
                    });
                });
        });
    }
}

internal sealed class UpdateSubjectRequestValidator : AbstractValidator<UpdateSubjectRequest>
{
    public UpdateSubjectRequestValidator()
    {
        RuleFor(request => request.Code).NotEmpty().Must(Subject.IsValidCode);
        RuleFor(request => request.Groups).NotNull();
        AcademicRules.Groups(this, request => request.Groups);
        RuleFor(request => request.Version).Must(AcademicVersion.IsValid);
    }
}

internal sealed class SaveAcademicTranslationRequestValidator : AbstractValidator<SaveAcademicTranslationRequest>
{
    public SaveAcademicTranslationRequestValidator()
    {
        RuleFor(request => request.Name).Must(AcademicRules.IsName);
        RuleFor(request => request.Description).Must(AcademicRules.IsDescription);
        RuleFor(request => request.Version).Must(AcademicVersion.IsValid).When(request => request.Version is not null);
    }
}

internal sealed class AcademicVersionRequestValidator : AbstractValidator<AcademicVersionRequest>
{
    public AcademicVersionRequestValidator() => RuleFor(request => request.Version).Must(AcademicVersion.IsValid);
}

internal sealed class AcademicVersionQueryValidator : AbstractValidator<AcademicVersionQuery>
{
    public AcademicVersionQueryValidator() => RuleFor(request => request.Version).Must(AcademicVersion.IsValid);
}

internal sealed class ReorderSubjectsRequestValidator : AbstractValidator<ReorderSubjectsRequest>
{
    public ReorderSubjectsRequestValidator()
    {
        RuleFor(request => request.EditionId).NotEmpty();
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
