using FluentValidation;
using LearningPlatform.Application.Common.Paging;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content;

/// <summary>
/// The shape rules of the content requests (C0): enabled, distinct languages; a title and a Markdown body within their
/// limits after normalization; valid version tokens, anchors, categories and texts. Violations are the standard
/// <c>400 validation.failed</c>. The handlers decide everything that depends on stored state.
/// </summary>
internal static class ContentRules
{
    /// <summary>At least one translation; no null entries; every language at most once.</summary>
    public static bool AreDistinct(IReadOnlyList<TextNoteTranslationInput>? translations) =>
        translations is { Count: > 0 }
        && translations.All(item => item is not null)
        && translations.Select(item => item.LanguageCode).Distinct(StringComparer.Ordinal).Count() == translations.Count;
}

/// <summary>One translation: an enabled language, a title and a body valid after normalization.</summary>
internal sealed class TextNoteTranslationInputValidator : AbstractValidator<TextNoteTranslationInput>
{
    public TextNoteTranslationInputValidator(ILocalizationSettingsReader settings)
    {
        RuleFor(item => item.LanguageCode)
            .NotEmpty()
            .MaximumLength(TextNoteText.LanguageCodeMaxLength)
            .MustAsync(async (code, token) => (await settings.GetAsync(token)).Languages.Any(language => language.Code == code));
        RuleFor(item => item.Title).Must(title => TextNoteText.NormalizeTitle(title) is not null);
        RuleFor(item => item.Body).Must(body => TextNoteText.NormalizeBody(body) is not null);
    }
}

internal sealed class CreateTextNoteRequestValidator : AbstractValidator<CreateTextNoteRequest>
{
    public CreateTextNoteRequestValidator(ILocalizationSettingsReader settings)
    {
        RuleFor(request => request.AnchorKind).Must(kind => ContentWorkflowPolicy.TryParseAnchorKind(kind, out _));
        RuleFor(request => request.AnchorId).NotEmpty();
        RuleFor(request => request.Translations).Must(ContentRules.AreDistinct);
        RuleForEach(request => request.Translations).SetValidator(new TextNoteTranslationInputValidator(settings))
            .When(request => ContentRules.AreDistinct(request.Translations));
    }
}

internal sealed class SaveTextNoteDraftRequestValidator : AbstractValidator<SaveTextNoteDraftRequest>
{
    public SaveTextNoteDraftRequestValidator(ILocalizationSettingsReader settings)
    {
        RuleFor(request => request.Version).Must(ContentVersionToken.IsValid);
        RuleFor(request => request.Translations).Must(ContentRules.AreDistinct);
        RuleForEach(request => request.Translations).SetValidator(new TextNoteTranslationInputValidator(settings))
            .When(request => ContentRules.AreDistinct(request.Translations));
    }
}

internal sealed class CreateContentVersionRequestValidator : AbstractValidator<CreateContentVersionRequest>
{
    public CreateContentVersionRequestValidator()
    {
        RuleFor(request => request.SourceVersionId).NotEmpty();
        RuleFor(request => request.Version).Must(ContentVersionToken.IsValid);
    }
}

internal sealed class ContentVersionActionRequestValidator : AbstractValidator<ContentVersionActionRequest>
{
    public ContentVersionActionRequestValidator() => RuleFor(request => request.Version).Must(ContentVersionToken.IsValid);
}

internal sealed class ArchiveContentItemRequestValidator : AbstractValidator<ArchiveContentItemRequest>
{
    public ArchiveContentItemRequestValidator() => RuleFor(request => request.Version).Must(ContentVersionToken.IsValid);
}

internal sealed class SetContentPreviewRequestValidator : AbstractValidator<SetContentPreviewRequest>
{
    public SetContentPreviewRequestValidator() => RuleFor(request => request.Version).Must(ContentVersionToken.IsValid);
}

/// <summary>C.2: a Student list names its anchor and pages like every other list.</summary>
internal sealed class StudentContentListRequestValidator : AbstractValidator<StudentContentListRequest>
{
    public StudentContentListRequestValidator()
    {
        RuleFor(request => request.AnchorKind).Must(kind => ContentWorkflowPolicy.TryParseAnchorKind(kind, out _));
        RuleFor(request => request.AnchorId).NotEmpty();
        RuleFor(request => request.Page).InclusiveBetween(1, PagingLimits.MaxPage);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PagingLimits.MaxPageSize);
    }
}

internal sealed class RequestContentRevisionRequestValidator : AbstractValidator<RequestContentRevisionRequest>
{
    public RequestContentRevisionRequestValidator()
    {
        RuleFor(request => request.Version).Must(ContentVersionToken.IsValid);
        RuleFor(request => request.Comment).Must(text => TextNoteText.NormalizeDecisionText(text) is not null);
    }
}

internal sealed class WithdrawContentRequestValidator : AbstractValidator<WithdrawContentRequest>
{
    public WithdrawContentRequestValidator()
    {
        RuleFor(request => request.Version).Must(ContentVersionToken.IsValid);
        RuleFor(request => request.Category).Must(category => ContentWorkflowPolicy.TryParseCategory(category, out _));
        RuleFor(request => request.Reason).Must(text => TextNoteText.NormalizeDecisionText(text) is not null);
    }
}

internal sealed class RestoreContentRequestValidator : AbstractValidator<RestoreContentRequest>
{
    public RestoreContentRequestValidator()
    {
        RuleFor(request => request.Version).Must(ContentVersionToken.IsValid);
        RuleFor(request => request.Reason).Must(text => TextNoteText.NormalizeDecisionText(text) is not null);
    }
}

internal sealed class ContentAssetListRequestValidator : AbstractValidator<ContentAssetListRequest>
{
    public ContentAssetListRequestValidator()
    {
        RuleFor(request => request.Page).InclusiveBetween(1, PagingLimits.MaxPage);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PagingLimits.MaxPageSize);
    }
}

internal sealed class ContentItemListRequestValidator : AbstractValidator<ContentItemListRequest>
{
    public ContentItemListRequestValidator()
    {
        RuleFor(request => request.AnchorKind).Must(kind => ContentWorkflowPolicy.TryParseAnchorKind(kind, out _));
        RuleFor(request => request.ContentType).Must(type => ContentWorkflowPolicy.TryParseContentType(type, out _))
            .When(request => request.ContentType is not null);
        RuleFor(request => request.AnchorId).NotNull().NotEqual(Guid.Empty);
        RuleFor(request => request.Page).InclusiveBetween(1, PagingLimits.MaxPage);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PagingLimits.MaxPageSize);
    }
}
