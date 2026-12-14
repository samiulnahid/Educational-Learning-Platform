using FluentValidation;
using LearningPlatform.Application.Common.Paging;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Assessment;

/// <summary>
/// The shape rules of the assessment requests (L5): titles in distinct enabled languages; 1–10 rules of 1–50 questions
/// with a valid difficulty or none, at most 100 questions; answers with a position and distinct option ids. Violations
/// are the standard <c>400 validation.failed</c>; the handlers decide everything that depends on stored state.
/// </summary>
internal static class QuizValidation
{
    public static bool AreDistinct(IReadOnlyList<QuizTranslationInput>? translations) =>
        translations is { Count: > 0 }
        && translations.All(item => item is not null)
        && translations.Select(item => item.LanguageCode).Distinct(StringComparer.Ordinal).Count() == translations.Count;

    public static bool AreValidRules(IReadOnlyList<QuizRuleInput>? rules) =>
        rules is { Count: >= 1 and <= QuizRules.MaxRules }
        && rules.All(rule => rule is not null
            && rule.QuestionCount is >= 1 and <= QuizRules.MaxQuestionsPerRule
            && (rule.Difficulty is null || ContentWorkflowPolicy.TryParseDifficulty(rule.Difficulty, out _)))
        && rules.Sum(rule => rule.QuestionCount) <= QuizRules.MaxQuestions;

    public static void Rules<T>(
        AbstractValidator<T> validator, ILocalizationSettingsReader settings, Func<T, IReadOnlyList<QuizTranslationInput>> translations, Func<T, IReadOnlyList<QuizRuleInput>> rules)
    {
        validator.RuleFor(request => translations(request)).Must(AreDistinct).OverridePropertyName("translations");
        validator.RuleForEach(request => translations(request)).ChildRules(text =>
        {
            text.RuleFor(item => item.LanguageCode)
                .NotEmpty()
                .MaximumLength(TextNoteText.LanguageCodeMaxLength)
                .MustAsync(async (code, token) => (await settings.GetAsync(token)).Languages.Any(language => language.Code == code));
            text.RuleFor(item => item.Title).Must(title => QuizRules.NormalizeTitle(title) is not null);
            text.RuleFor(item => item.Description).Must(description => QuizRules.NormalizeDescription(description) is not null)
                .When(item => !string.IsNullOrWhiteSpace(item.Description));
        }).When(request => AreDistinct(translations(request))).OverridePropertyName("translations");
        validator.RuleFor(request => rules(request)).Must(AreValidRules).OverridePropertyName("rules");
    }
}

internal sealed class CreateQuizRequestValidator : AbstractValidator<CreateQuizRequest>
{
    public CreateQuizRequestValidator(ILocalizationSettingsReader settings)
    {
        RuleFor(request => request.AnchorKind).Must(kind => ContentWorkflowPolicy.TryParseAnchorKind(kind, out _));
        RuleFor(request => request.AnchorId).NotEmpty();
        QuizValidation.Rules(this, settings, request => request.Translations, request => request.Rules);
    }
}

internal sealed class UpdateQuizRequestValidator : AbstractValidator<UpdateQuizRequest>
{
    public UpdateQuizRequestValidator(ILocalizationSettingsReader settings)
    {
        RuleFor(request => request.Version).Must(ContentVersionToken.IsValid);
        QuizValidation.Rules(this, settings, request => request.Translations, request => request.Rules);
    }
}

internal sealed class QuizActionRequestValidator : AbstractValidator<QuizActionRequest>
{
    public QuizActionRequestValidator() => RuleFor(request => request.Version).Must(ContentVersionToken.IsValid);
}

internal sealed class SetQuizPreviewRequestValidator : AbstractValidator<SetQuizPreviewRequest>
{
    public SetQuizPreviewRequestValidator() => RuleFor(request => request.Version).Must(ContentVersionToken.IsValid);
}

internal sealed class QuizListRequestValidator : AbstractValidator<QuizListRequest>
{
    public QuizListRequestValidator()
    {
        RuleFor(request => request.AnchorKind).Must(kind => ContentWorkflowPolicy.TryParseAnchorKind(kind, out _));
        RuleFor(request => request.AnchorId).NotNull().NotEqual(Guid.Empty);
        RuleFor(request => request.Page).InclusiveBetween(1, PagingLimits.MaxPage);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PagingLimits.MaxPageSize);
    }
}

internal sealed class StudentQuizListRequestValidator : AbstractValidator<StudentQuizListRequest>
{
    public StudentQuizListRequestValidator()
    {
        RuleFor(request => request.AnchorKind).Must(kind => ContentWorkflowPolicy.TryParseAnchorKind(kind, out _));
        RuleFor(request => request.AnchorId).NotNull().NotEqual(Guid.Empty);
        RuleFor(request => request.Page).InclusiveBetween(1, PagingLimits.MaxPage);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PagingLimits.MaxPageSize);
    }
}

internal sealed class SubmitQuizAttemptRequestValidator : AbstractValidator<SubmitQuizAttemptRequest>
{
    public SubmitQuizAttemptRequestValidator()
    {
        RuleFor(request => request.Answers).NotNull().Must(answers => answers is null || answers.Count <= QuizRules.MaxQuestions);
        RuleForEach(request => request.Answers).ChildRules(answer =>
        {
            answer.RuleFor(item => item.Position).InclusiveBetween(1, QuizRules.MaxQuestions);
            answer.RuleFor(item => item.OptionIds).NotNull().Must(ids => ids is null || ids.Count <= QuestionRules.MaxOptions);
        }).When(request => request.Answers is not null);
    }
}
