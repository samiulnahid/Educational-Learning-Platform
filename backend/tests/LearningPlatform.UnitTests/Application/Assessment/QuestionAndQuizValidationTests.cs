using FluentValidation;
using LearningPlatform.Application.Assessment;
using LearningPlatform.Application.Common.Localization;
using LearningPlatform.Application.Content.Questions;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.UnitTests.Application.Assessment;

/// <summary>L4/L5 request shapes and question text rules without a database (OB-41 duplicate keys included).</summary>
public sealed class QuestionAndQuizValidationTests
{
    private static readonly IValidator<CreateMcqQuestionRequest> Question = new CreateMcqQuestionRequestValidator(new Settings());
    private static readonly IValidator<CreateQuizRequest> Quiz = new CreateQuizRequestValidator(new Settings());
    private static readonly IValidator<SubmitQuizAttemptRequest> Submit = new SubmitQuizAttemptRequestValidator();

    [Fact]
    public async Task CreateMcqQuestion_AValidRequest_Passes()
    {
        Assert.True((await Question.ValidateAsync(QuestionRequest())).IsValid);
    }

    public static TheoryData<string, CreateMcqQuestionRequest> InvalidQuestions => new()
    {
        { "one option", QuestionRequest() with { Options = [Option(true)] } },
        { "nine options", QuestionRequest() with { Options = [.. Enumerable.Range(0, 9).Select(index => Option(index == 0))] } },
        { "no correct option", QuestionRequest() with { Options = [Option(false), Option(false)] } },
        { "an option without text", QuestionRequest() with { Options = [Option(true), new McqOptionInput(false, [])] } },
        { "an option language twice", QuestionRequest() with { Options = [Option(true), new McqOptionInput(false, [new("en", "a"), new("en", "b")])] } },
        { "an option in an unknown language", QuestionRequest() with { Options = [Option(true), new McqOptionInput(false, [new("fr", "a")])] } },
        { "a blank option text", QuestionRequest() with { Options = [Option(true), new McqOptionInput(false, [new("en", "   ")])] } },
        { "a too long option text", QuestionRequest() with { Options = [Option(true), new McqOptionInput(false, [new("en", new string('x', QuestionRules.OptionTextMaxLength + 1))])] } },
        { "an unknown difficulty", QuestionRequest() with { Difficulty = "easy" } },
        { "an invalid tag", QuestionRequest() with { Tags = ["ok", "no_underscores"] } },
        { "a duplicate tag after normalization", QuestionRequest() with { Tags = ["Algebra", " algebra "] } },
        { "eleven tags", QuestionRequest() with { Tags = [.. Enumerable.Range(0, 11).Select(index => $"tag {index}")] } },
        { "an explanation language twice", QuestionRequest() with { Explanations = [new("en", "a"), new("en", "b")] } },
        { "a too long explanation", QuestionRequest() with { Explanations = [new("en", new string('x', QuestionRules.ExplanationMaxLength + 1))] } },
        { "no stem", QuestionRequest() with { Translations = [] } },
        { "an unknown anchor kind", QuestionRequest() with { AnchorKind = "Lesson" } },
    };

    [Theory]
    [MemberData(nameof(InvalidQuestions))]
    public async Task CreateMcqQuestion_AnInvalidShape_Fails(string scenario, CreateMcqQuestionRequest request)
    {
        Assert.False((await Question.ValidateAsync(request)).IsValid, scenario);
    }

    [Fact]
    public void QuestionRules_NormalizeTagsAndDuplicateKeys()
    {
        Assert.Equal("linear equations", QuestionRules.NormalizeTag("  Linear   Equations "));
        Assert.Equal("বীজগণিত", QuestionRules.NormalizeTag("বীজগণিত"));
        Assert.Null(QuestionRules.NormalizeTag("-leading"));
        Assert.Null(QuestionRules.NormalizeTag(new string('a', QuestionRules.TagMaxLength + 1)));
        Assert.Equal(QuestionRules.DuplicateKey("What  is\n2 + 2?"), QuestionRules.DuplicateKey("  what is 2 + 2?  "));
        Assert.NotEqual(QuestionRules.DuplicateKey("What is 2 + 2?"), QuestionRules.DuplicateKey("What is 2 + 3?"));
        // NFC: a decomposed é matches the composed one.
        Assert.Equal(QuestionRules.DuplicateKey("café"), QuestionRules.DuplicateKey("café"));
    }

    public static TheoryData<string, IReadOnlyList<QuizRuleInput>> InvalidRules => new()
    {
        { "no rule", [] },
        { "eleven rules", [.. Enumerable.Range(0, QuizRules.MaxRules + 1).Select(_ => new QuizRuleInput(null, 1))] },
        { "zero questions", [new(null, 0)] },
        { "too many in a rule", [new(null, QuizRules.MaxQuestionsPerRule + 1)] },
        { "too many in total", [new(null, 50), new("Easy", 50), new("Hard", 1)] },
        { "an unknown difficulty", [new("hard", 1)] },
    };

    [Theory]
    [MemberData(nameof(InvalidRules))]
    public async Task CreateQuiz_InvalidRules_Fail(string scenario, IReadOnlyList<QuizRuleInput> rules)
    {
        Assert.True((await Quiz.ValidateAsync(QuizRequest([new(null, 5), new("Hard", 2)]))).IsValid);
        Assert.False((await Quiz.ValidateAsync(QuizRequest(rules))).IsValid, scenario);
    }

    [Fact]
    public async Task CreateQuiz_TitlesAreDistinctNonBlankAndBounded()
    {
        Assert.False((await Quiz.ValidateAsync(QuizRequest([new(null, 1)]) with { Translations = [new("en", "A", null), new("en", "B", null)] })).IsValid);
        Assert.False((await Quiz.ValidateAsync(QuizRequest([new(null, 1)]) with { Translations = [new("en", " ", null)] })).IsValid);
        Assert.False((await Quiz.ValidateAsync(QuizRequest([new(null, 1)]) with { Translations = [new("en", new string('x', QuizRules.TitleMaxLength + 1), null)] })).IsValid);
        Assert.True((await Quiz.ValidateAsync(QuizRequest([new(null, 1)]) with { Translations = [new("bn", "অনুশীলন", "বর্ণনা")] })).IsValid);
    }

    [Fact]
    public async Task SubmitQuizAttempt_BoundsPositionsAndSelections()
    {
        Assert.True((await Submit.ValidateAsync(new SubmitQuizAttemptRequest([new(1, [Guid.NewGuid()]), new(2, [])]))).IsValid);
        Assert.False((await Submit.ValidateAsync(new SubmitQuizAttemptRequest([new(0, [])]))).IsValid);
        Assert.False((await Submit.ValidateAsync(new SubmitQuizAttemptRequest([new(1, [.. Enumerable.Range(0, QuestionRules.MaxOptions + 1).Select(_ => Guid.NewGuid())])]))).IsValid);
        Assert.False((await Submit.ValidateAsync(new SubmitQuizAttemptRequest(null!))).IsValid);
    }

    private static McqOptionInput Option(bool correct) => new(correct, [new("en", correct ? "Right" : "Wrong")]);

    private static CreateMcqQuestionRequest QuestionRequest() =>
        new("Class", Guid.NewGuid(), [new("en", "Q1", "What is 2 + 2?")], "Easy", ["arithmetic"], [Option(true), Option(false)], [new("en", "Because 2 + 2 = 4.")]);

    private static CreateQuizRequest QuizRequest(IReadOnlyList<QuizRuleInput> rules) =>
        new("Subject", Guid.NewGuid(), [new("en", "Practice", null)], rules);

    private sealed class Settings : ILocalizationSettingsReader
    {
        public Task<LocalizationSettings> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LocalizationSettings("bn", SupportedLanguages.All));
    }
}
