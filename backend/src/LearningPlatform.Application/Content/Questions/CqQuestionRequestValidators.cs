using FluentValidation;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content.Questions;

/// <summary>
/// The shape rules of the CQ requests (L6.2): the label and stem translations as for a TextNote; a difficulty; up to 10
/// distinct valid tags; 1–10 parts, each with whole-number marks from 1 to 20, at least one prompt, and prompts, model
/// answers and marking guides in distinct enabled languages with valid texts. Whether every part has a prompt and a model
/// answer in the platform default language is decided at submit (a Draft may be incomplete). Violations are the standard
/// <c>400 validation.failed</c>.
/// </summary>
internal static class CqQuestionValidation
{
    public static bool AreValidParts(IReadOnlyList<CqPartInput>? parts) =>
        parts is { Count: >= CqRules.MinParts and <= CqRules.MaxParts } && parts.All(part => part is not null);

    public static void Rules<T>(
        AbstractValidator<T> validator,
        ILocalizationSettingsReader settings,
        Func<T, IReadOnlyList<TextNoteTranslationInput>> translations,
        Func<T, string> difficulty,
        Func<T, IReadOnlyList<string>> tags,
        Func<T, IReadOnlyList<CqPartInput>> parts)
    {
        validator.RuleFor(request => translations(request)).Must(ContentRules.AreDistinct).OverridePropertyName("translations");
        validator.RuleForEach(request => translations(request)).SetValidator(new TextNoteTranslationInputValidator(settings))
            .When(request => ContentRules.AreDistinct(translations(request))).OverridePropertyName("translations");
        validator.RuleFor(request => difficulty(request)).Must(value => ContentWorkflowPolicy.TryParseDifficulty(value, out _)).OverridePropertyName("difficulty");
        validator.RuleFor(request => tags(request)).Must(QuestionValidation.AreValidTags).OverridePropertyName("tags");
        validator.RuleFor(request => parts(request)).Must(AreValidParts).OverridePropertyName("parts");
        validator.RuleForEach(request => parts(request)).SetValidator(new CqPartInputValidator(settings))
            .When(request => AreValidParts(parts(request))).OverridePropertyName("parts");
    }
}

internal sealed class CqPartInputValidator : AbstractValidator<CqPartInput>
{
    public CqPartInputValidator(ILocalizationSettingsReader settings)
    {
        RuleFor(part => part.Marks).Must(CqRules.IsValidMarks);
        RuleFor(part => part.Prompts).Must(texts => texts is { Count: > 0 } && QuestionValidation.AreDistinct(texts));
        RuleForEach(part => part.Prompts).ChildRules(text => QuestionTextRules.Apply(text, settings, CqRules.NormalizePrompt))
            .When(part => part.Prompts is { Count: > 0 } && QuestionValidation.AreDistinct(part.Prompts));
        RuleFor(part => part.ModelAnswers).Must(QuestionValidation.AreDistinct);
        RuleForEach(part => part.ModelAnswers).ChildRules(text => QuestionTextRules.Apply(text, settings, CqRules.NormalizeModelAnswer))
            .When(part => QuestionValidation.AreDistinct(part.ModelAnswers));
        RuleFor(part => part.MarkingGuides).Must(QuestionValidation.AreDistinct);
        RuleForEach(part => part.MarkingGuides).ChildRules(text => QuestionTextRules.Apply(text, settings, CqRules.NormalizeMarkingGuide))
            .When(part => QuestionValidation.AreDistinct(part.MarkingGuides));
    }
}

internal sealed class CreateCqQuestionRequestValidator : AbstractValidator<CreateCqQuestionRequest>
{
    public CreateCqQuestionRequestValidator(ILocalizationSettingsReader settings)
    {
        RuleFor(request => request.AnchorKind).Must(kind => ContentWorkflowPolicy.TryParseAnchorKind(kind, out _));
        RuleFor(request => request.AnchorId).NotEmpty();
        CqQuestionValidation.Rules(this, settings, r => r.Translations, r => r.Difficulty, r => r.Tags, r => r.Parts);
    }
}

internal sealed class SaveCqQuestionDraftRequestValidator : AbstractValidator<SaveCqQuestionDraftRequest>
{
    public SaveCqQuestionDraftRequestValidator(ILocalizationSettingsReader settings)
    {
        RuleFor(request => request.Version).Must(ContentVersionToken.IsValid);
        CqQuestionValidation.Rules(this, settings, r => r.Translations, r => r.Difficulty, r => r.Tags, r => r.Parts);
    }
}
