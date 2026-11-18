using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.UnitTests.Domain.Academic;

/// <summary>L1.1: the academic reference data, the item lifecycle, subject groups, codes and translations.</summary>
public sealed class AcademicDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 13, 10, 0, 0, TimeSpan.Zero);

    private static Class ClassOf(int grade) => AcademicReferenceData.Classes.Single(candidate => candidate.Grade == grade);

    private static Subject NewSubject(int grade = 9, params SubjectGroup[] groups) =>
        new(AcademicReferenceData.InitialEdition, ClassOf(grade), "phy", 1, groups);

    // ---- Reference data ----

    [Fact]
    public void Classes_AreExactlyGrades5To12_WithFixedIds()
    {
        var expected = Enumerable.Range(5, 8)
            .Select(grade => ((short)grade, new Guid($"00000000-0000-7000-8000-00000000{1000 + grade:D4}")))
            .ToList();

        Assert.Equal(expected, AcademicReferenceData.Classes.Select(schoolClass => (schoolClass.Grade, schoolClass.Id)).ToList());
        Assert.Equal(new Guid("00000000-0000-7000-8000-000000001009"), AcademicReferenceData.ClassId(9));
        Assert.Throws<ArgumentOutOfRangeException>(() => AcademicReferenceData.ClassId(4));
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(8, false)]
    [InlineData(9, true)]
    [InlineData(12, true)]
    public void SupportsGroups_OnlyForClasses9To12(int grade, bool expected)
    {
        Assert.Equal(expected, ClassOf(grade).SupportsGroups);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(13)]
    public void Class_OutsideGrades5To12_Throws(short grade)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Class(Guid.NewGuid(), grade));
    }

    [Fact]
    public void InitialEdition_IsTheProvisionalNctbBanglaVersion()
    {
        var edition = AcademicReferenceData.InitialEdition;

        Assert.Equal(new Guid("00000000-0000-7000-8000-000000002001"), edition.Id);
        Assert.Equal("NCTB-BN-INITIAL", edition.Code);
        Assert.Equal("NCTB Bangla Version — Initial Edition", edition.Label);
        Assert.Equal("NCTB", edition.Board);
        Assert.Equal(EditionStream.BanglaVersion, edition.Stream);
        Assert.Equal("bn", edition.PrimaryLanguageCode);
        Assert.Equal(EditionStatus.Active, edition.Status);
        Assert.True(edition.IsProvisional);
        Assert.Null(edition.OfficialTitle);
        Assert.Null(edition.OfficialYear);
        Assert.Single(Enum.GetValues<EditionStream>()); // no NCTB English Version (decision 5)
    }

    [Fact]
    public void FixedIds_AreDistinctAcrossRolesPermissionsClassesAndEditions()
    {
        var ids = SystemRoles.All.Select(role => role.Id)
            .Concat(Permissions.Catalog.Select(entry => entry.Id))
            .Concat(AcademicReferenceData.Classes.Select(schoolClass => schoolClass.Id))
            .Append(AcademicReferenceData.InitialEditionId)
            .ToList();

        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Theory]
    [InlineData("nctb-bn")]
    [InlineData("-NCTB")]
    [InlineData("NCTB BN")]
    [InlineData("")]
    public void Edition_WithInvalidCode_Throws(string code)
    {
        Assert.Throws<ArgumentException>(() => new CurriculumEdition(
            Guid.NewGuid(), code, "Label", "NCTB", EditionStream.BanglaVersion, "bn", EditionStatus.Active, true, null, null));
    }

    [Fact]
    public void Edition_VerifiedWithoutOfficialTitle_OrOtherBoard_Throws()
    {
        Assert.Throws<ArgumentException>(() => new CurriculumEdition(
            Guid.NewGuid(), "NCTB-X", "Label", "NCTB", EditionStream.BanglaVersion, "bn", EditionStatus.Active, false, null, null));
        Assert.Throws<ArgumentException>(() => new CurriculumEdition(
            Guid.NewGuid(), "CAM-X", "Label", "Cambridge", EditionStream.BanglaVersion, "bn", EditionStatus.Active, true, null, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CurriculumEdition(
            Guid.NewGuid(), "NCTB-X", "Label", "NCTB", EditionStream.BanglaVersion, "bn", EditionStatus.Active, true, null, 1999));
    }

    // ---- Lifecycle ----

    [Fact]
    public void NewItem_IsDraft_AtItsPosition_WithAnId()
    {
        var chapter = new Chapter(Guid.NewGuid(), 3);

        Assert.Equal(NodeStatus.Draft, chapter.Status);
        Assert.Equal(3, chapter.DisplayOrder);
        Assert.NotEqual(Guid.Empty, chapter.Id);
        Assert.False(chapter.WasEverPublished);
        Assert.Equal(AcademicNodeKind.Chapter, chapter.Kind);
    }

    [Fact]
    public void Publish_SetsBothTimes_RepublishKeepsTheFirst()
    {
        var topic = new Topic(Guid.NewGuid(), 1);

        topic.Publish(Now);
        topic.Unpublish();
        topic.Publish(Now.AddDays(1));

        Assert.Equal(NodeStatus.Published, topic.Status);
        Assert.Equal(Now, topic.FirstPublishedAt);
        Assert.Equal(Now.AddDays(1), topic.PublishedAt);
    }

    [Fact]
    public void ArchiveAndRestore_ReturnToDraft_AndArchivedIsReadOnly()
    {
        var subject = NewSubject();
        subject.Publish(Now);

        subject.Archive();

        Assert.False(subject.IsEditable);
        Assert.Throws<InvalidOperationException>(() => subject.ChangeCode("CHE"));
        Assert.Throws<InvalidOperationException>(() => subject.SetTranslation("bn", "পদার্থবিজ্ঞান", null));
        Assert.Throws<InvalidOperationException>(() => subject.Publish(Now));
        subject.MoveTo(2); // an archived item keeps its place among its siblings

        subject.Restore();

        Assert.Equal(NodeStatus.Draft, subject.Status);
        Assert.Equal(2, subject.DisplayOrder);
        Assert.True(subject.IsEditable);
    }

    [Fact]
    public void InvalidTransitions_Throw()
    {
        var subtopic = new Subtopic(Guid.NewGuid(), 1);

        Assert.Throws<InvalidOperationException>(subtopic.Unpublish);
        Assert.Throws<InvalidOperationException>(subtopic.Restore);
        subtopic.Archive();
        Assert.Throws<InvalidOperationException>(subtopic.Archive);
        Assert.Throws<InvalidOperationException>(subtopic.Unpublish);
    }

    [Fact]
    public void Delete_OnlyANeverPublishedDraft()
    {
        var neverPublished = new Chapter(Guid.NewGuid(), 1);
        var oncePublished = new Chapter(Guid.NewGuid(), 2);
        oncePublished.Publish(Now);
        oncePublished.Unpublish();
        var published = new Chapter(Guid.NewGuid(), 3);
        published.Publish(Now);

        neverPublished.MarkDeleted(Now, Guid.NewGuid());

        Assert.True(neverPublished.IsDeleted);
        Assert.Equal(Now, neverPublished.DeletedAt);
        Assert.Throws<InvalidOperationException>(() => oncePublished.MarkDeleted(Now, null));
        Assert.Throws<InvalidOperationException>(() => published.MarkDeleted(Now, null));
        Assert.Throws<InvalidOperationException>(() => neverPublished.MarkDeleted(Now, null));
        Assert.Throws<InvalidOperationException>(() => neverPublished.MoveTo(1));
        Assert.Throws<InvalidOperationException>(neverPublished.Archive);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Position_StartsAt1(int displayOrder)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Topic(Guid.NewGuid(), displayOrder));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Topic(Guid.NewGuid(), 1).MoveTo(displayOrder));
    }

    [Fact]
    public void Children_NeedAParent()
    {
        Assert.Throws<ArgumentException>(() => new Chapter(Guid.Empty, 1));
        Assert.Throws<ArgumentException>(() => new Topic(Guid.Empty, 1));
        Assert.Throws<ArgumentException>(() => new Subtopic(Guid.Empty, 1));
    }

    // ---- Subjects: edition, code and groups ----

    [Fact]
    public void Subject_BelongsToItsEditionAndClass_CodeIsUpperCased()
    {
        var subject = NewSubject(10);

        Assert.Equal(AcademicReferenceData.InitialEditionId, subject.EditionId);
        Assert.Equal(AcademicReferenceData.ClassId(10), subject.ClassId);
        Assert.Equal("PHY", subject.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("-PHY")]
    [InlineData("PHY 1")]
    [InlineData("পদার্থ")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ12345")] // 31 characters
    public void Subject_WithInvalidCode_Throws(string code)
    {
        Assert.False(Subject.IsValidCode(code));
        Assert.Throws<ArgumentException>(() => new Subject(AcademicReferenceData.InitialEdition, ClassOf(6), code, 1, []));
    }

    [Fact]
    public void Subject_UnderARetiredEdition_Throws()
    {
        var retired = new CurriculumEdition(
            Guid.NewGuid(), "NCTB-OLD", "Old", "NCTB", EditionStream.BanglaVersion, "bn", EditionStatus.Retired, true, null, null);

        Assert.Throws<InvalidOperationException>(() => new Subject(retired, ClassOf(6), "BAN", 1, []));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(8)]
    public void Groups_ForClasses5To8_Throw(int grade)
    {
        Assert.Throws<InvalidOperationException>(() => NewSubject(grade, SubjectGroup.Science));
        Assert.Empty(NewSubject(grade).Groups); // no group: common (the only option below Class 9)
    }

    [Fact]
    public void Groups_ForClasses9To12_AreDistinct_AndCanBeReplacedOrCleared()
    {
        var subject = NewSubject(11, SubjectGroup.Science, SubjectGroup.Humanities, SubjectGroup.Science);

        Assert.Equal([SubjectGroup.Science, SubjectGroup.Humanities], subject.Groups.Select(group => group.GroupCode));
        Assert.All(subject.Groups, group => Assert.Equal(subject.Id, group.SubjectId));

        var science = subject.Groups.Single(group => group.GroupCode == SubjectGroup.Science);
        var removed = subject.SetGroups(ClassOf(11), [SubjectGroup.BusinessStudies, SubjectGroup.Science]);
        Assert.Equal([SubjectGroup.Humanities], removed.Select(group => group.GroupCode));
        Assert.Equal([SubjectGroup.Science, SubjectGroup.BusinessStudies], subject.Groups.Select(group => group.GroupCode));
        Assert.Same(science, subject.Groups.First()); // a group that stays keeps its row

        Assert.Empty(subject.SetGroups(ClassOf(11), [SubjectGroup.Science, SubjectGroup.BusinessStudies])); // no change
        Assert.Equal(2, subject.SetGroups(ClassOf(11), []).Count);
        Assert.Empty(subject.Groups); // common to every group

        subject.SetGroups(ClassOf(11), [SubjectGroup.Humanities]); // a removed group can be added again
        Assert.Equal([SubjectGroup.Humanities], subject.Groups.Select(group => group.GroupCode));
    }

    [Fact]
    public void Groups_WithAnotherClass_OrUnknownGroup_Throw()
    {
        var subject = NewSubject(9);

        Assert.Throws<ArgumentException>(() => subject.SetGroups(ClassOf(10), [SubjectGroup.Science]));
        Assert.Throws<ArgumentOutOfRangeException>(() => subject.SetGroups(ClassOf(9), [(SubjectGroup)99]));
    }

    // ---- Translations ----

    [Fact]
    public void Translation_IsTrimmedAndNfcNormalized_AndUpdatedInPlace()
    {
        var subject = NewSubject();

        var added = subject.SetTranslation("en", "  Cafe\u0301  ", "   "); // "Café" written with a combining accent (NFD), blank description
        var addedText = (added.Name, added.Description);
        var updated = subject.SetTranslation("en", "Physics", "Motion and energy.");

        Assert.Equal(("Café", (string?)null), addedText);
        Assert.Same(added, updated);
        Assert.Single(subject.Translations);
        Assert.Equal(subject.Id, updated.SubjectId);
        Assert.Equal(("Physics", "Motion and energy."), (updated.Name, updated.Description));
        Assert.False(updated.Update(" Physics ", "Motion and energy."));
    }

    [Fact]
    public void Translation_Bangla_And_English_AreSeparateRows_AndCanBeRemoved()
    {
        var chapter = new Chapter(Guid.NewGuid(), 1);
        chapter.SetTranslation("bn", "গতি", null);
        chapter.SetTranslation("en", "Motion", null);

        var removed = chapter.RemoveTranslation("en");

        Assert.NotNull(removed);
        Assert.Equal(("en", "Motion", chapter.Id), (removed.LanguageCode, removed.Name, removed.ChapterId));
        Assert.Null(chapter.RemoveTranslation("en"));
        Assert.Equal(["bn"], chapter.Translations.Select(translation => translation.LanguageCode));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Translation_WithBlankName_Throws(string name)
    {
        Assert.Throws<ArgumentException>(() => new Topic(Guid.NewGuid(), 1).SetTranslation("bn", name, null));
    }

    [Fact]
    public void Translation_LengthLimits_CountCharacters()
    {
        var topic = new Topic(Guid.NewGuid(), 1);

        topic.SetTranslation("bn", new string('ক', AcademicTranslation.NameMaxLength), new string('খ', AcademicTranslation.DescriptionMaxLength));
        Assert.Throws<ArgumentException>(() => topic.SetTranslation("en", new string('a', AcademicTranslation.NameMaxLength + 1), null));
        Assert.Throws<ArgumentException>(() => topic.SetTranslation("en", "Name", new string('a', AcademicTranslation.DescriptionMaxLength + 1)));
    }
}
