using FluentValidation;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content.Questions;

/// <summary>
/// The shape rules of the question requests (L4): the label and stem translations as for a TextNote; a difficulty;
/// up to 10 distinct valid tags; 2–8 options with at least one correct, each with distinct enabled languages and valid
/// texts; explanations in distinct enabled languages. Whether every option has the platform default language is
/// decided at submit (a Draft may be incomplete). Violations are the standard <c>400 validation.failed</c>.
/// </summary>
internal static class QuestionValidation
{
    public static bool AreDistinct(IReadOnlyList<QuestionTextInput>? texts) =>
        texts is not null
        && texts.All(item => item is not null)
        && texts.Select(item => item.LanguageCode).Distinct(StringComparer.Ordinal).Count() == texts.Count;

    public static bool AreValidTags(IReadOnlyList<string>? tags)
    {
        if (tags is null || tags.Count > QuestionRules.MaxTags)
        {
            return false;
        }

        var normalized = tags.Select(QuestionRules.NormalizeTag).ToArray();
        return normalized.All(tag => tag is not null) && normalized.Distinct(StringComparer.Ordinal).Count() == normalized.Length;
    }

    public static bool AreValidOptions(IReadOnlyList<McqOptionInput>? options) =>
        options is { Count: >= QuestionRules.MinOptions and <= QuestionRules.MaxOptions }
        && options.All(option => option is not null)
        && options.Any(option => option.IsCorrect);

    public static void Rules<T>(
        AbstractValidator<T> validator,
        ILocalizationSettingsReader settings,
        Func<T, IReadOnlyList<TextNoteTranslationInput>> translations,
        Func<T, string> difficulty,
        Func<T, IReadOnlyList<string>> tags,
        Func<T, IReadOnlyList<McqOptionInput>> options,
        Func<T, IReadOnlyList<QuestionTextInput>> explanations)
    {
        validator.RuleFor(request => translations(request)).Must(ContentRules.AreDistinct).OverridePropertyName("translations");
        validator.RuleForEach(request => translations(request)).SetValidator(new TextNoteTranslationInputValidator(settings))
            .When(request => ContentRules.AreDistinct(translations(request))).OverridePropertyName("translations");
        validator.RuleFor(request => difficulty(request)).Must(value => ContentWorkflowPolicy.TryParseDifficulty(value, out _)).OverridePropertyName("difficulty");
        validator.RuleFor(request => tags(request)).Must(AreValidTags).OverridePropertyName("tags");
        validator.RuleFor(request => options(request)).Must(AreValidOptions).OverridePropertyName("options");
        validator.RuleForEach(request => options(request)).SetValidator(new McqOptionInputValidator(settings))
            .When(request => AreValidOptions(options(request))).OverridePropertyName("options");
        validator.RuleFor(request => explanations(request)).Must(AreDistinct).OverridePropertyName("explanations");
        validator.RuleForEach(request => explanations(request)).ChildRules(text => QuestionTextRules.Apply(text, settings, QuestionRules.NormalizeExplanation))
            .When(request => AreDistinct(explanations(request))).OverridePropertyName("explanations");
    }
}

/// <summary>A text in an enabled language, valid after normalization (a plain helper: it is not a scanned validator type).</summary>
internal static class QuestionTextRules
{
    public static void Apply(InlineValidator<QuestionTextInput> text, ILocalizationSettingsReader settings, Func<string?, string?> normalize)
    {
        text.RuleFor(item => item.LanguageCode)
            .NotEmpty()
            .MaximumLength(TextNoteText.LanguageCodeMaxLength)
            .MustAsync(async (code, token) => (await settings.GetAsync(token)).Languages.Any(language => language.Code == code));
        text.RuleFor(item => item.Text).Must(value => normalize(value) is not null);
    }
}

internal sealed class McqOptionInputValidator : AbstractValidator<McqOptionInput>
{
    public McqOptionInputValidator(ILocalizationSettingsReader settings)
    {
        RuleFor(option => option.Texts).Must(texts => texts is { Count: > 0 } && QuestionValidation.AreDistinct(texts));
        RuleForEach(option => option.Texts).ChildRules(text => QuestionTextRules.Apply(text, settings, QuestionRules.NormalizeOptionText))
            .When(option => option.Texts is { Count: > 0 } && QuestionValidation.AreDistinct(option.Texts));
    }
}

internal sealed class CreateMcqQuestionRequestValidator : AbstractValidator<CreateMcqQuestionRequest>
{
    public CreateMcqQuestionRequestValidator(ILocalizationSettingsReader settings)
    {
        RuleFor(request => request.AnchorKind).Must(kind => ContentWorkflowPolicy.TryParseAnchorKind(kind, out _));
        RuleFor(request => request.AnchorId).NotEmpty();
        QuestionValidation.Rules(this, settings, r => r.Translations, r => r.Difficulty, r => r.Tags, r => r.Options, r => r.Explanations);
    }
}

internal sealed class SaveMcqQuestionDraftRequestValidator : AbstractValidator<SaveMcqQuestionDraftRequest>
{
    public SaveMcqQuestionDraftRequestValidator(ILocalizationSettingsReader settings)
    {
        RuleFor(request => request.Version).Must(ContentVersionToken.IsValid);
        QuestionValidation.Rules(this, settings, r => r.Translations, r => r.Difficulty, r => r.Tags, r => r.Options, r => r.Explanations);
    }
}
