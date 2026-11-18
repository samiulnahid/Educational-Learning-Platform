using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Academic.Common;
using LearningPlatform.Application.Academic.Subjects;
using LearningPlatform.Application.Common.Localization;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Domain.Academic;

namespace LearningPlatform.UnitTests.Application.Academic;

/// <summary>L1.2a: versions, content-language rules (B3), response mapping, class scope and request validation.</summary>
public sealed class AcademicSubjectRulesTests
{
    private static readonly AcademicLanguageContext English = new("en", "bn", ["bn", "en"]);
    private static readonly AcademicLanguageContext Bangla = new("bn", "bn", ["bn", "en"]);

    // ---- Versions ----

    [Theory]
    [InlineData("0", true)]
    [InlineData("4294967295", true)]
    [InlineData("4294967296", false)]
    [InlineData("-1", false)]
    [InlineData(" 1", false)]
    [InlineData("1.0", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Version_IsAnUnsignedDecimal(string? value, bool valid)
    {
        Assert.Equal(valid, AcademicVersion.IsValid(value));
    }

    [Fact]
    public void Version_Matches_OnlyTheCurrentValue()
    {
        Assert.Equal("42", AcademicVersion.Format(42));
        Assert.True(AcademicVersion.Matches("42", 42));
        Assert.False(AcademicVersion.Matches("41", 42));
        Assert.False(AcademicVersion.Matches(null, 42));
    }

    // ---- Content languages ----

    [Theory]
    [InlineData("bn", "bn", new[] { "bn" })]
    [InlineData("bn", "en", new[] { "bn", "en" })]
    [InlineData("en", "bn", new[] { "en", "bn" })]
    public void Required_IsThePrimaryLanguageAndThePlatformDefault(string primary, string platformDefault, string[] expected)
    {
        Assert.Equal(expected, AcademicLanguages.Required(primary, platformDefault));
    }

    [Fact]
    public void DisplayTranslation_InterfaceLanguage_ThenDefault_ThenPrimary_ThenAny()
    {
        TranslationRow bn = new("bn", "বাংলা", null, 1), en = new("en", "Bangla", null, 2), fr = new("fr", "Bengali", null, 3);
        var englishDefault = new AcademicLanguageContext("en", "en", ["bn", "en"]);

        Assert.Equal(en, AcademicLanguages.DisplayTranslation([bn, en], English, "bn"));
        Assert.Equal(bn, AcademicLanguages.DisplayTranslation([bn], English, "bn"));          // platform default
        Assert.Equal(bn, AcademicLanguages.DisplayTranslation([bn], englishDefault, "bn"));   // edition primary (B3)
        Assert.Equal(fr, AcademicLanguages.DisplayTranslation([fr], englishDefault, "bn"));   // any
        Assert.Null(AcademicLanguages.DisplayTranslation([], English, "bn"));
    }

    [Fact]
    public void Summary_ShowsCompleteness_AndVisibility()
    {
        var row = Row(NodeStatus.Draft, [new("bn", "পদার্থবিজ্ঞান", null, 7)], [SubjectGroup.Humanities, SubjectGroup.Science]);

        var english = SubjectResponses.ToSummary(row, English);
        var published = SubjectResponses.ToSummary(row with { Status = NodeStatus.Published }, Bangla);

        Assert.Equal(("পদার্থবিজ্ঞান", "bn", true), (english.Name, english.NameLanguage, english.IsNameFallback));
        Assert.Equal(["bn"], english.TranslationLanguages);
        Assert.Equal(["en"], english.MissingLanguages);
        Assert.Empty(english.RequiredMissing);
        Assert.Equal(["Science", "Humanities"], english.Groups);
        Assert.Equal(("Subject", "Draft", "NotPublished", "5"), (english.Kind, english.Status, english.Visibility, english.Version));
        Assert.Equal(("Published", "Visible", false), (published.Status, published.Visibility, published.IsNameFallback));
    }

    [Fact]
    public void Summary_WithoutTheRequiredTranslation_ListsIt()
    {
        var summary = SubjectResponses.ToSummary(Row(NodeStatus.Draft, [new("en", "Physics", null, 1)], []), English);

        Assert.Equal(["bn"], summary.RequiredMissing);
        Assert.Equal(("Physics", false), (summary.Name, summary.IsNameFallback));
    }

    [Fact]
    public void Detail_OrdersTranslations_AndHasNoAncestors()
    {
        var detail = SubjectResponses.ToDetail(Row(NodeStatus.Draft, [new("en", "Physics", "Motion.", 9), new("bn", "পদার্থবিজ্ঞান", null, 8)], []), English);

        Assert.Equal(["bn", "en"], detail.Translations.Select(t => t.LanguageCode));
        Assert.Equal(("Motion.", "9"), (detail.Translations[1].Description, detail.Translations[1].Version));
        Assert.Empty(detail.Ancestors);
    }

    // ---- Class scope ----

    [Fact]
    public void ClassScope_AllOrExactlyTheListedClasses()
    {
        var nine = AcademicReferenceData.ClassId(9);

        Assert.True(ClassScope.All.Contains(nine));
        Assert.False(ClassScope.None.Contains(nine));
        Assert.True(new ClassScope(false, new HashSet<Guid> { nine }).Contains(nine));
        Assert.False(new ClassScope(false, new HashSet<Guid> { nine }).Contains(AcademicReferenceData.ClassId(10)));
    }

    // ---- Validation ----

    [Theory]
    [InlineData("PHY", new string[0], "1", true)]
    [InlineData("phy-2", new[] { "Science", "Humanities" }, "1", true)]
    [InlineData("PHY 2", new string[0], "1", false)]
    [InlineData("PHY", new[] { "Arts" }, "1", false)]
    [InlineData("PHY", new[] { "Science", "Science" }, "1", false)]
    [InlineData("PHY", new string[0], "x", false)]
    public void UpdateRequest_Validation(string code, string[] groups, string version, bool valid)
    {
        Assert.Equal(valid, new UpdateSubjectRequestValidator().Validate(new UpdateSubjectRequest(code, groups, version)).IsValid);
    }

    [Fact]
    public async Task CreateRequest_Validation_ChecksLanguagesAgainstTheEnabledOnes()
    {
        var validator = new CreateSubjectRequestValidator(new Settings());
        var valid = new CreateSubjectRequest(AcademicReferenceData.InitialEditionId, "BAN", null, [new("bn", "বাংলা", null)]);

        Assert.True((await validator.ValidateAsync(valid)).IsValid);
        Assert.False((await validator.ValidateAsync(valid with { Translations = [new("fr", "Bengali", null)] })).IsValid);
        Assert.False((await validator.ValidateAsync(valid with { Translations = [] })).IsValid);
        Assert.False((await validator.ValidateAsync(valid with { Translations = [new("bn", "ক", null), new("bn", "খ", null)] })).IsValid);
        Assert.False((await validator.ValidateAsync(valid with { Translations = [new("bn", "ক", new string('x', AcademicTranslation.DescriptionMaxLength + 1))] })).IsValid);
        Assert.False((await validator.ValidateAsync(valid with { EditionId = Guid.Empty })).IsValid);
    }

    [Fact]
    public void ReorderRequest_Validation()
    {
        var validator = new ReorderSubjectsRequestValidator();
        var id = Guid.NewGuid();

        Assert.True(validator.Validate(new ReorderSubjectsRequest(Guid.NewGuid(), [new(id, "3")])).IsValid);
        Assert.False(validator.Validate(new ReorderSubjectsRequest(Guid.NewGuid(), [])).IsValid);
        Assert.False(validator.Validate(new ReorderSubjectsRequest(Guid.NewGuid(), [new(id, "3"), new(id, "4")])).IsValid);
        Assert.False(validator.Validate(new ReorderSubjectsRequest(Guid.NewGuid(), [new(id, "v3")])).IsValid);
        Assert.False(validator.Validate(new ReorderSubjectsRequest(Guid.NewGuid(),
            Enumerable.Range(0, AcademicNode.MaxChildren + 1).Select(_ => new AcademicReorderItem(Guid.NewGuid(), "1")).ToArray())).IsValid);
    }

    [Fact]
    public void ErrorCodes_AreModuleScoped_AndUnique()
    {
        Assert.All(AcademicErrorCodes.All, code => Assert.Matches("^academic\\.[a-z_]+\\.[a-z_]+$", code));
        Assert.Equal(AcademicErrorCodes.All.Count, AcademicErrorCodes.All.Distinct().Count());
        Assert.All(AcademicAuditEvents.All, action => Assert.True(LearningPlatform.Application.Common.Auditing.AuditEvent.IsValidAction(action), action));
    }

    private static SubjectRow Row(NodeStatus status, TranslationRow[] translations, SubjectGroup[] groups) =>
        new(Guid.NewGuid(), AcademicReferenceData.ClassId(9), AcademicReferenceData.InitialEditionId, "bn", "PHY", 1, status, groups, translations,
            0, 5, DateTimeOffset.UnixEpoch, null, null, null);

    private sealed class Settings : ILocalizationSettingsReader
    {
        public Task<LocalizationSettings> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LocalizationSettings("bn", SupportedLanguages.All));
    }
}
