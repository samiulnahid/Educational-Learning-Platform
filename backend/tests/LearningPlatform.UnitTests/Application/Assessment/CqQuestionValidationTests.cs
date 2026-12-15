using FluentValidation;
using LearningPlatform.Application.Common.Localization;
using LearningPlatform.Application.Content.Questions;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.UnitTests.Application.Assessment;

/// <summary>L6.2 CQ request shapes, text rules and completeness without a database (owner decision L6-D11).</summary>
public sealed class CqQuestionValidationTests
{
    private static readonly IValidator<CreateCqQuestionRequest> Create = new CreateCqQuestionRequestValidator(new Settings());
    private static readonly IValidator<SaveCqQuestionDraftRequest> Save = new SaveCqQuestionDraftRequestValidator(new Settings());

    [Fact]
    public async Task CreateCqQuestion_AValidRequest_Passes()
    {
        Assert.True((await Create.ValidateAsync(Request())).IsValid);
    }

    [Fact]
    public async Task CreateCqQuestion_TheLimits_Pass()
    {
        var parts = Enumerable.Range(0, CqRules.MaxParts).Select(index => new CqPartInput(
            index == 0 ? CqRules.MinMarks : CqRules.MaxMarks,
            [new("en", new string('p', CqRules.PromptMaxLength)), new("bn", "প্রশ্ন")],
            [new("en", new string('a', CqRules.ModelAnswerMaxLength))],
            [new("en", new string('g', CqRules.MarkingGuideMaxLength))])).ToArray();
        Assert.True((await Create.ValidateAsync(Request() with { Parts = parts })).IsValid);
    }

    [Fact]
    public async Task CreateCqQuestion_ADraftWithoutModelAnswerOrGuide_Passes()
    {
        Assert.True((await Create.ValidateAsync(Request() with { Parts = [new CqPartInput(2, [new("en", "Prompt")], [], [])] })).IsValid);
    }

    public static TheoryData<string, CreateCqQuestionRequest> InvalidRequests => new()
    {
        { "no parts", Request() with { Parts = [] } },
        { "eleven parts", Request() with { Parts = [.. Enumerable.Range(0, CqRules.MaxParts + 1).Select(_ => Part())] } },
        { "zero marks", Request() with { Parts = [Part(marks: 0)] } },
        { "21 marks", Request() with { Parts = [Part(marks: CqRules.MaxMarks + 1)] } },
        { "negative marks", Request() with { Parts = [Part(marks: -1)] } },
        { "no prompt", Request() with { Parts = [new CqPartInput(2, [], [new("en", "A")], [])] } },
        { "a blank prompt", Request() with { Parts = [new CqPartInput(2, [new("en", "  ")], [], [])] } },
        { "a too long prompt", Request() with { Parts = [new CqPartInput(2, [new("en", new string('p', CqRules.PromptMaxLength + 1))], [], [])] } },
        { "a too long model answer", Request() with { Parts = [new CqPartInput(2, [new("en", "P")], [new("en", new string('a', CqRules.ModelAnswerMaxLength + 1))], [])] } },
        { "a too long marking guide", Request() with { Parts = [new CqPartInput(2, [new("en", "P")], [], [new("en", new string('g', CqRules.MarkingGuideMaxLength + 1))])] } },
        { "a prompt language twice", Request() with { Parts = [new CqPartInput(2, [new("en", "a"), new("en", "b")], [], [])] } },
        { "a model answer language twice", Request() with { Parts = [new CqPartInput(2, [new("en", "P")], [new("en", "a"), new("en", "b")], [])] } },
        { "a marking guide in an unknown language", Request() with { Parts = [new CqPartInput(2, [new("en", "P")], [], [new("fr", "g")])] } },
        { "a blank model answer", Request() with { Parts = [new CqPartInput(2, [new("en", "P")], [new("en", " ")], [])] } },
        { "an unknown difficulty", Request() with { Difficulty = "easy" } },
        { "a duplicate tag after normalization", Request() with { Tags = ["Algebra", " algebra "] } },
        { "no stem", Request() with { Translations = [] } },
        { "an unknown anchor kind", Request() with { AnchorKind = "Lesson" } },
    };

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task CreateCqQuestion_AnInvalidShape_Fails(string scenario, CreateCqQuestionRequest request)
    {
        Assert.False((await Create.ValidateAsync(request)).IsValid, scenario);
    }

    [Fact]
    public async Task SaveCqQuestionDraft_NeedsAVersionToken()
    {
        var request = Request();
        Assert.False((await Save.ValidateAsync(new SaveCqQuestionDraftRequest("not-a-token", request.Translations, request.Difficulty, request.Tags, request.Parts))).IsValid);
    }

    [Fact]
    public void CqRules_NormalizeTextsAndMarks()
    {
        Assert.Equal("Explain.", CqRules.NormalizePrompt("  Explain.  "));
        Assert.Equal("é".Normalize(System.Text.NormalizationForm.FormC), CqRules.NormalizeModelAnswer("é"));
        Assert.Null(CqRules.NormalizeMarkingGuide("   "));
        Assert.Null(CqRules.NormalizePrompt(null));
        Assert.Null(CqRules.NormalizePrompt(new string('x', CqRules.PromptMaxLength + 1)));
        Assert.True(CqRules.IsValidMarks(1));
        Assert.True(CqRules.IsValidMarks(20));
        Assert.False(CqRules.IsValidMarks(0));
        Assert.False(CqRules.IsValidMarks(21));
    }

    [Fact]
    public void Normalize_KeepsTheOrderAndMarks_AndGivesNewPartIds()
    {
        var parts = new[] { Part(marks: 3), Part(marks: 5) };
        var first = CqQuestionHandlers.Normalize("Hard", [" Algebra "], parts);
        var second = CqQuestionHandlers.Normalize("Hard", [" Algebra "], parts);
        Assert.Equal((QuestionDifficulty.Hard, 8), (first.Difficulty, first.TotalMarks));
        Assert.Equal(["algebra"], first.Tags);
        Assert.Equal([3, 5], first.Parts.Select(part => part.Marks));
        Assert.Empty(first.Parts.Select(part => part.Id).Intersect(second.Parts.Select(part => part.Id)));
        var copy = first.WithNewPartIds();
        Assert.Equal(first.Parts.Select(part => part.Marks), copy.Parts.Select(part => part.Marks));
        Assert.Empty(first.Parts.Select(part => part.Id).Intersect(copy.Parts.Select(part => part.Id)));
    }

    [Fact]
    public void IsCompleteIn_NeedsAPromptAndAModelAnswerInTheRequiredLanguage_NotAMarkingGuide()
    {
        QuestionText[] Texts(string language) => [new(language, "text")];
        CqQuestionContent Cq(params CqPartContent[] parts) => new(QuestionDifficulty.Medium, [], parts);
        CqPartContent Part(string prompt, string answer, int marks = 2) => new(Guid.NewGuid(), marks, Texts(prompt), Texts(answer), []);

        Assert.True(Cq(Part("bn", "bn"), Part("bn", "bn", 20)).IsCompleteIn("bn"));
        Assert.False(Cq().IsCompleteIn("bn"));
        Assert.False(Cq(Part("en", "bn")).IsCompleteIn("bn"));
        Assert.False(Cq(Part("bn", "en")).IsCompleteIn("bn"));
        Assert.False(Cq(new CqPartContent(Guid.NewGuid(), 2, Texts("bn"), [], Texts("bn"))).IsCompleteIn("bn"));
        Assert.False(Cq(Part("bn", "bn", 21)).IsCompleteIn("bn"));
        Assert.False(Cq([.. Enumerable.Range(0, CqRules.MaxParts + 1).Select(_ => Part("bn", "bn"))]).IsCompleteIn("bn"));
    }

    private static CreateCqQuestionRequest Request() =>
        new("Class", Guid.NewGuid(), [new("en", "CQ 1", "A stem")], "Medium", ["algebra"], [Part(), Part(marks: 4)]);

    private static CqPartInput Part(int marks = 2) =>
        new(marks, [new("en", "Prompt"), new("bn", "প্রশ্ন")], [new("en", "Model answer")], [new("en", "Guide")]);

    private sealed class Settings : ILocalizationSettingsReader
    {
        public Task<LocalizationSettings> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LocalizationSettings("bn", SupportedLanguages.All));
    }
}
