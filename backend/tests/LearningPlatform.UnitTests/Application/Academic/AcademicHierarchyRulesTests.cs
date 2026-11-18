using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Academic.Common;
using LearningPlatform.Application.Academic.Hierarchy;
using LearningPlatform.Application.Common.Localization;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Domain.Academic;

namespace LearningPlatform.UnitTests.Application.Academic;

/// <summary>L1.2b: the fixed hierarchy, node responses (visibility through ancestors), polymorphic translations and validators.</summary>
public sealed class AcademicHierarchyRulesTests
{
    private static readonly AcademicLanguageContext English = new("en", "bn", ["bn", "en"]);

    [Fact]
    public void Hierarchy_IsSubjectChapterTopicSubtopic()
    {
        Assert.Null(AcademicHierarchy.ParentOf(AcademicNodeKind.Subject));
        Assert.Equal(AcademicNodeKind.Subject, AcademicHierarchy.ParentOf(AcademicNodeKind.Chapter));
        Assert.Equal(AcademicNodeKind.Chapter, AcademicHierarchy.ParentOf(AcademicNodeKind.Topic));
        Assert.Equal(AcademicNodeKind.Topic, AcademicHierarchy.ParentOf(AcademicNodeKind.Subtopic));
        Assert.Equal(AcademicNodeKind.Chapter, AcademicHierarchy.ChildOf(AcademicNodeKind.Subject));
        Assert.Null(AcademicHierarchy.ChildOf(AcademicNodeKind.Subtopic));
    }

    [Theory]
    [InlineData(AcademicNodeKind.Chapter)]
    [InlineData(AcademicNodeKind.Topic)]
    [InlineData(AcademicNodeKind.Subtopic)]
    public void NewChild_IsADraftOfTheLevel_UnderItsParent(AcademicNodeKind kind)
    {
        var parent = Guid.NewGuid();

        var node = AcademicHierarchy.NewChild(kind, parent, 4);

        Assert.Equal((kind, NodeStatus.Draft, 4), (node.Kind, node.Status, node.DisplayOrder));
        Assert.Throws<ArgumentOutOfRangeException>(() => AcademicHierarchy.NewChild(AcademicNodeKind.Subject, parent, 1));
    }

    [Theory]
    [InlineData(AcademicNodeKind.Chapter)]
    [InlineData(AcademicNodeKind.Topic)]
    [InlineData(AcademicNodeKind.Subtopic)]
    public void PolymorphicTranslations_UseTheLevelsOwnRules(AcademicNodeKind kind)
    {
        var node = AcademicHierarchy.NewChild(kind, Guid.NewGuid(), 1);

        var added = node.SetContentTranslation("bn", "  আলো ", null);
        node.SetContentTranslation("en", "Light", null);
        var removed = node.RemoveContentTranslation("en");

        Assert.Equal("আলো", added.Name);
        Assert.Equal("en", removed!.LanguageCode);
        Assert.Null(node.RemoveContentTranslation("en"));
        Assert.Equal(["bn"], node.GetTranslations().Select(t => t.LanguageCode));
        node.Archive();
        Assert.Throws<InvalidOperationException>(() => node.SetContentTranslation("en", "Light", null));
    }

    [Fact]
    public void NodeSummary_IsHiddenByAnAncestor_UntilEveryAncestorIsPublished()
    {
        var subject = Chain(AcademicNodeKind.Subject, NodeStatus.Draft);
        var chapter = Chain(AcademicNodeKind.Chapter, NodeStatus.Published);
        var row = Row(NodeStatus.Published);

        Assert.Equal("HiddenByAncestor", NodeResponses.ToSummary(row, [subject, chapter], English).Visibility);
        Assert.Equal("Visible", NodeResponses.ToSummary(row, [subject with { Status = NodeStatus.Published }, chapter], English).Visibility);
        Assert.Equal("NotPublished", NodeResponses.ToSummary(row with { Status = NodeStatus.Archived }, [subject, chapter], English).Visibility);
    }

    [Fact]
    public void NodeDetail_HasTheAncestorsWithDisplayNames_AndTheSubjectsClassAndEdition()
    {
        var subject = Chain(AcademicNodeKind.Subject, NodeStatus.Published, [new("bn", "গণিত", null, 1), new("en", "Mathematics", null, 2)]);
        var detail = NodeResponses.ToDetail(Row(NodeStatus.Draft), [subject], English);

        Assert.Equal(("Subject", "Mathematics"), (detail.Ancestors.Single().Kind, detail.Ancestors.Single().Name));
        Assert.Equal((subject.ClassId, subject.EditionId, "Topic", (string?)null), (detail.Node.ClassId, detail.Node.EditionId, detail.Node.Kind, detail.Node.Code));
        Assert.Empty(detail.Node.Groups);
        Assert.Equal(["en"], detail.Node.MissingLanguages);
    }

    [Fact]
    public async Task Validators_RouteLanguage_ListFilter_CreateAndReorder()
    {
        var settings = new Settings();

        Assert.True((await new AcademicLanguageRouteValidator(settings).ValidateAsync(new AcademicLanguageRoute { LanguageCode = "bn" })).IsValid);
        Assert.False((await new AcademicLanguageRouteValidator(settings).ValidateAsync(new AcademicLanguageRoute { LanguageCode = "fr" })).IsValid);
        Assert.False((await new AcademicNodeListRequestValidator(settings).ValidateAsync(new AcademicNodeListRequest { MissingLanguage = "xx" })).IsValid);
        Assert.True((await new AcademicNodeListRequestValidator(settings).ValidateAsync(new AcademicNodeListRequest { MissingLanguage = "en", Status = "Archived" })).IsValid);
        Assert.False((await new AcademicNodeListRequestValidator(settings).ValidateAsync(new AcademicNodeListRequest { Status = "Hidden" })).IsValid);
        Assert.True((await new CreateAcademicNodeRequestValidator(settings).ValidateAsync(new CreateAcademicNodeRequest([new("bn", "অধ্যায়", null)]))).IsValid);
        Assert.False((await new CreateAcademicNodeRequestValidator(settings).ValidateAsync(new CreateAcademicNodeRequest([]))).IsValid);
        Assert.False((await new CreateAcademicNodeRequestValidator(settings).ValidateAsync(new CreateAcademicNodeRequest([new("de", "Kapitel", null)]))).IsValid);
        var id = Guid.NewGuid();
        Assert.True(new ReorderAcademicNodesRequestValidator().Validate(new ReorderAcademicNodesRequest([new(id, "1")])).IsValid);
        Assert.False(new ReorderAcademicNodesRequestValidator().Validate(new ReorderAcademicNodesRequest([new(id, "1"), new(id, "2")])).IsValid);
    }

    [Fact]
    public void NotFound_IsTheErrorOfTheLevel()
    {
        Assert.Equal(AcademicErrorCodes.SubjectNotFound, AcademicErrors.NotFound(AcademicNodeKind.Subject).Code);
        Assert.Equal(AcademicErrorCodes.ChapterNotFound, AcademicErrors.NotFound(AcademicNodeKind.Chapter).Code);
        Assert.Equal(AcademicErrorCodes.TopicNotFound, AcademicErrors.NotFound(AcademicNodeKind.Topic).Code);
        Assert.Equal(AcademicErrorCodes.SubtopicNotFound, AcademicErrors.NotFound(AcademicNodeKind.Subtopic).Code);
        Assert.Equal(21, AcademicErrorCodes.All.Count);
    }

    private static ChainItem Chain(AcademicNodeKind kind, NodeStatus status, TranslationRow[]? translations = null) =>
        new(kind, Guid.NewGuid(), AcademicReferenceData.ClassId(9), AcademicReferenceData.InitialEditionId, "bn", status, translations ?? [new("bn", "নাম", null, 1)]);

    private static NodeRow Row(NodeStatus status) =>
        new(Guid.NewGuid(), AcademicNodeKind.Topic, Guid.NewGuid(), 1, status, [new("bn", "টপিক", null, 3)], 0, 3, DateTimeOffset.UnixEpoch, null, null, null);

    private sealed class Settings : ILocalizationSettingsReader
    {
        public Task<LocalizationSettings> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LocalizationSettings("bn", SupportedLanguages.All));
    }
}
