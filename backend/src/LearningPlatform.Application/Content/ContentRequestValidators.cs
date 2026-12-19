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
        RuleFor(request => request.Kind).Must(kind => ContentWorkflowPolicy.TryParseKind(kind, out _)).When(request => request.Kind is not null);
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
        RuleFor(request => request.Kind).Must(kind => ContentWorkflowPolicy.TryParseKind(kind, out _)).When(request => request.Kind is not null);
    }
}

/// <summary>
/// L3.1: a video's anchor kind must be a known name (the handler refuses any but Topic and Subtopic with
/// <c>422 content.video.anchor_not_allowed</c>), and its translations follow the lesson rules (title and description).
/// </summary>
internal sealed class CreateVideoRequestValidator : AbstractValidator<CreateVideoRequest>
{
    public CreateVideoRequestValidator(ILocalizationSettingsReader settings)
    {
        RuleFor(request => request.AnchorKind).Must(kind => ContentWorkflowPolicy.TryParseAnchorKind(kind, out _));
        RuleFor(request => request.AnchorId).NotEmpty();
        RuleFor(request => request.Translations).Must(ContentRules.AreDistinct);
        RuleForEach(request => request.Translations).SetValidator(new TextNoteTranslationInputValidator(settings))
            .When(request => ContentRules.AreDistinct(request.Translations));
    }
}

/// <summary>L3.1: a video Draft's title and description translations, with the version token.</summary>
internal sealed class SaveVideoDraftRequestValidator : AbstractValidator<SaveVideoDraftRequest>
{
    public SaveVideoDraftRequestValidator(ILocalizationSettingsReader settings)
    {
        RuleFor(request => request.Version).Must(ContentVersionToken.IsValid);
        RuleFor(request => request.Translations).Must(ContentRules.AreDistinct);
        RuleForEach(request => request.Translations).SetValidator(new TextNoteTranslationInputValidator(settings))
            .When(request => ContentRules.AreDistinct(request.Translations));
    }
}

/// <summary>L2.1: 1–200 distinct, non-empty item ids and a well-formed order token.</summary>
internal sealed class ReorderContentLessonsRequestValidator : AbstractValidator<ReorderContentLessonsRequest>
{
    public ReorderContentLessonsRequestValidator()
    {
        RuleFor(request => request.Version).Must(ContentOrderToken.IsValid);
        RuleFor(request => request.ItemIds)
            .Must(ids => ids is { Count: > 0 and <= ContentOrderToken.MaxItems }
                && ids.All(id => id != Guid.Empty)
                && ids.Distinct().Count() == ids.Count);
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

/// <summary>L3.2a: the Draft's token and a positive file size (the platform's limit is checked by the handler).</summary>
internal sealed class ReserveVideoUploadRequestValidator : AbstractValidator<ReserveVideoUploadRequest>
{
    public ReserveVideoUploadRequestValidator()
    {
        RuleFor(request => request.Version).Must(ContentVersionToken.IsValid);
        RuleFor(request => request.SizeBytes).GreaterThan(0);
    }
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
        // L2.1: a kind filter names a lesson kind and lists lessons only (with no type, or the TextNote type).
        RuleFor(request => request.Kind).Must(kind => ContentWorkflowPolicy.TryParseKind(kind, out _))
            .When(request => request.Kind is not null);
        RuleFor(request => request.ContentType).Equal(nameof(ContentType.TextNote))
            .When(request => request.Kind is not null && request.ContentType is not null);
        RuleFor(request => request.AnchorId).NotNull().NotEqual(Guid.Empty);
        RuleFor(request => request.Page).InclusiveBetween(1, PagingLimits.MaxPage);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PagingLimits.MaxPageSize);
    }
}
