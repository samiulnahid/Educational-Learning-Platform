using FluentValidation;
using LearningPlatform.Application.Common.Paging;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Assessment;

/// <summary>
/// The shape rules of the test requests (L6.1): titles as for quizzes; 1–600 minutes; 1–10 attempts; a window that
/// opens before it closes; 1–100 distinct question items. Violations are the standard <c>400 validation.failed</c>; the
/// handlers decide everything that depends on stored state (the question items, the clock, the lifecycle).
/// </summary>
internal static class TestValidation
{
    public static bool AreValidQuestions(IReadOnlyList<Guid>? itemIds) =>
        itemIds is { Count: >= 1 and <= TestRules.MaxQuestions }
        && itemIds.All(id => id != Guid.Empty)
        && itemIds.Distinct().Count() == itemIds.Count;

    public static void Rules<T>(
        AbstractValidator<T> validator,
        ILocalizationSettingsReader settings,
        Func<T, IReadOnlyList<QuizTranslationInput>> translations,
        Func<T, (int Duration, DateTimeOffset OpensAt, DateTimeOffset ClosesAt, int MaxAttempts)> schedule,
        Func<T, IReadOnlyList<Guid>> questions)
    {
        validator.RuleFor(request => translations(request)).Must(QuizValidation.AreDistinct).OverridePropertyName("translations");
        validator.RuleForEach(request => translations(request)).ChildRules(text =>
        {
            text.RuleFor(item => item.LanguageCode)
                .NotEmpty()
                .MaximumLength(TextNoteText.LanguageCodeMaxLength)
                .MustAsync(async (code, token) => (await settings.GetAsync(token)).Languages.Any(language => language.Code == code));
            text.RuleFor(item => item.Title).Must(title => QuizRules.NormalizeTitle(title) is not null);
            text.RuleFor(item => item.Description).Must(description => QuizRules.NormalizeDescription(description) is not null)
                .When(item => !string.IsNullOrWhiteSpace(item.Description));
        }).When(request => QuizValidation.AreDistinct(translations(request))).OverridePropertyName("translations");
        validator.RuleFor(request => schedule(request).Duration).InclusiveBetween(1, TestRules.MaxDurationMinutes).OverridePropertyName("durationMinutes");
        validator.RuleFor(request => schedule(request).MaxAttempts).InclusiveBetween(1, TestRules.MaxAttempts).OverridePropertyName("maxAttempts");
        validator.RuleFor(request => schedule(request))
            .Must(value => value.OpensAt < value.ClosesAt)
            .OverridePropertyName("closesAt");
        validator.RuleFor(request => questions(request)).Must(AreValidQuestions).OverridePropertyName("questionItemIds");
    }
}

internal sealed class CreateTestRequestValidator : AbstractValidator<CreateTestRequest>
{
    public CreateTestRequestValidator(ILocalizationSettingsReader settings)
    {
        RuleFor(request => request.AnchorKind).Must(kind => ContentWorkflowPolicy.TryParseAnchorKind(kind, out _));
        RuleFor(request => request.AnchorId).NotEmpty();
        TestValidation.Rules(this, settings, request => request.Translations,
            request => (request.DurationMinutes, request.OpensAt, request.ClosesAt, request.MaxAttempts), request => request.QuestionItemIds);
    }
}

internal sealed class UpdateTestRequestValidator : AbstractValidator<UpdateTestRequest>
{
    public UpdateTestRequestValidator(ILocalizationSettingsReader settings)
    {
        RuleFor(request => request.Version).Must(ContentVersionToken.IsValid);
        TestValidation.Rules(this, settings, request => request.Translations,
            request => (request.DurationMinutes, request.OpensAt, request.ClosesAt, request.MaxAttempts), request => request.QuestionItemIds);
    }
}

internal sealed class TestActionRequestValidator : AbstractValidator<TestActionRequest>
{
    public TestActionRequestValidator() => RuleFor(request => request.Version).Must(ContentVersionToken.IsValid);
}

internal sealed class SetTestPreviewRequestValidator : AbstractValidator<SetTestPreviewRequest>
{
    public SetTestPreviewRequestValidator() => RuleFor(request => request.Version).Must(ContentVersionToken.IsValid);
}

internal sealed class TestListRequestValidator : AbstractValidator<TestListRequest>
{
    public TestListRequestValidator()
    {
        RuleFor(request => request.AnchorKind).Must(kind => ContentWorkflowPolicy.TryParseAnchorKind(kind, out _));
        RuleFor(request => request.AnchorId).NotNull().NotEqual(Guid.Empty);
        RuleFor(request => request.Page).InclusiveBetween(1, PagingLimits.MaxPage);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PagingLimits.MaxPageSize);
    }
}

internal sealed class TestQuestionCandidateListRequestValidator : AbstractValidator<TestQuestionCandidateListRequest>
{
    public TestQuestionCandidateListRequestValidator()
    {
        RuleFor(request => request.AnchorKind).Must(kind => ContentWorkflowPolicy.TryParseAnchorKind(kind, out _));
        RuleFor(request => request.AnchorId).NotNull().NotEqual(Guid.Empty);
    }
}

internal sealed class StudentTestListRequestValidator : AbstractValidator<StudentTestListRequest>
{
    public StudentTestListRequestValidator()
    {
        RuleFor(request => request.AnchorKind).Must(kind => ContentWorkflowPolicy.TryParseAnchorKind(kind, out _));
        RuleFor(request => request.AnchorId).NotNull().NotEqual(Guid.Empty);
        RuleFor(request => request.Page).InclusiveBetween(1, PagingLimits.MaxPage);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PagingLimits.MaxPageSize);
    }
}

internal sealed class SaveTestAnswerRequestValidator : AbstractValidator<SaveTestAnswerRequest>
{
    public SaveTestAnswerRequestValidator() =>
        RuleFor(request => request.OptionIds).NotNull().Must(ids => ids is null || ids.Count <= QuestionRules.MaxOptions);
}

internal sealed class StudentUpcomingTestListRequestValidator : AbstractValidator<StudentUpcomingTestListRequest>
{
    public StudentUpcomingTestListRequestValidator()
    {
        RuleFor(request => request.Page).InclusiveBetween(1, PagingLimits.MaxPage);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PagingLimits.MaxPageSize);
    }
}
