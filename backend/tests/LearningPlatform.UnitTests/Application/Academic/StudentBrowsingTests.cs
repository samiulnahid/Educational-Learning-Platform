using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Academic.Common;
using LearningPlatform.Application.Academic.StudentBrowsing;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Localization;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.UnitTests.Application.Academic;

/// <summary>
/// C.1a Student browsing: the Student-only class scope (fail closed), the Student language fallback (decision B3
/// without the administrators' "any" step), the scope handed to every reader call, and the handlers' 404 answers,
/// with fakes (no database).
/// </summary>
public sealed class StudentBrowsingTests
{
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);
    private static readonly AcademicLanguageContext English = new("en", "bn", ["bn", "en"]);

    // ---- The Student class scope ----

    [Fact]
    public async Task Scope_Student_IsItsApprovedClasses()
    {
        var scope = new StudentClassScope(new FakeClassAccess(Scope(Class6)), new FakeUser(SystemRoles.Student));

        Assert.Equal([Class6], await scope.GetApprovedClassIdsAsync());
    }

    [Theory]
    [InlineData(SystemRoles.SuperAdmin)]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData(null)]
    public async Task Scope_AnyOtherRole_IsNoClass_EvenWithAScope(string? role)
    {
        var access = new FakeClassAccess(Scope(Class6));
        var scope = new StudentClassScope(access, new FakeUser(role));

        Assert.Empty(await scope.GetApprovedClassIdsAsync());
        Assert.Equal(0, access.Calls); // never asks Security for another role's scope
    }

    [Fact]
    public async Task Scope_AnAllClassesScope_IsNoClass_ForStudentBrowsing()
    {
        var scope = new StudentClassScope(new FakeClassAccess(ClassScope.All), new FakeUser(SystemRoles.Student));

        Assert.Empty(await scope.GetApprovedClassIdsAsync());
    }

    [Fact]
    public async Task Scope_WhenSecurityFails_TheErrorPropagates_AndNothingIsAnswered()
    {
        var scope = new StudentClassScope(new FakeClassAccess(failure: new InvalidOperationException("database unavailable")), new FakeUser(SystemRoles.Student));

        await Assert.ThrowsAsync<InvalidOperationException>(() => scope.GetApprovedClassIdsAsync());
    }

    // ---- The Student language fallback ----

    [Fact]
    public void Text_PrefersTheInterfaceLanguage_ThenTheDefault_ThenThePrimary_AndMarksTheFallback()
    {
        var both = new[] { Text("bn", "বাংলা"), Text("en", "English") };
        Assert.Equal(new StudentAcademicTextResponse("English", null, "en", false), StudentAcademicText.Choose(both, English, "bn"));

        var banglaOnly = new[] { Text("bn", "বাংলা") };
        Assert.Equal(new StudentAcademicTextResponse("বাংলা", null, "bn", true), StudentAcademicText.Choose(banglaOnly, English, "bn"));

        // A Bangla request, a Bangla platform default and an English-primary edition: the primary is the last step.
        var bangla = new AcademicLanguageContext("bn", "bn", ["bn", "en"]);
        Assert.Equal(new StudentAcademicTextResponse("English", null, "en", true), StudentAcademicText.Choose([Text("en", "English")], bangla, "en"));
    }

    [Fact]
    public void Text_NeverFallsBackToAnUnrelatedLanguage()
    {
        // Unlike the administrators' display rule, a Student never sees "any" translation outside the chain.
        Assert.Null(StudentAcademicText.Choose([Text("fr", "Français")], English, "bn"));
    }

    [Fact]
    public void RequestedLanguages_AreTheInterfaceLanguageAndTheDefault_WithoutDuplicates()
    {
        Assert.Equal(["en", "bn"], StudentAcademicText.RequestedLanguages(English));
        Assert.Equal(["bn"], StudentAcademicText.RequestedLanguages(new AcademicLanguageContext("bn", "bn", ["bn", "en"])));
    }

    // ---- Handlers ----

    [Fact]
    public async Task Classes_AreTheApprovedOnes_InGradeOrder_AndEmptyWithoutApproval()
    {
        var page = await Handlers(Scope(Class9, Class6)).Classes.HandleAsync(new AcademicPageRequest());
        Assert.Equal([Class6, Class9], page.Items.Select(item => item.Id));
        Assert.Equal([(short)6, (short)9], page.Items.Select(item => item.Grade));
        Assert.Equal(2, page.TotalCount);

        var none = await Handlers(ClassScope.None).Classes.HandleAsync(new AcademicPageRequest());
        Assert.Empty(none.Items);
        Assert.Equal(0, none.TotalCount);
    }

    [Fact]
    public async Task Subjects_OfAClassOutsideTheApprovedOnes_Are404_WithoutReadingTheTree()
    {
        var handlers = Handlers(Scope(Class6));

        var result = await handlers.Subjects.HandleAsync(Class9, new AcademicPageRequest());

        Assert.Equal(AcademicErrorCodes.ClassNotFound, result.Error!.Code);
        Assert.Equal(0, handlers.Tree.Calls);
    }

    [Fact]
    public async Task EveryReaderCall_GetsTheApprovedClasses_SoTheScopeIsAppliedInTheQuery()
    {
        var handlers = Handlers(Scope(Class6, Class9));
        var subject = Subject(Class6);
        var chapter = new VisibleChapterRow(Guid.NewGuid(), [Text("bn", "অধ্যায়")], subject);
        handlers.Tree.Subjects[subject.Id] = subject;
        handlers.Tree.Chapters[chapter.Id] = chapter;

        await handlers.Subjects.HandleAsync(Class6, new AcademicPageRequest());
        await handlers.Subject.HandleAsync(subject.Id);
        await handlers.Chapters.HandleAsync(subject.Id, new AcademicPageRequest());
        await handlers.Chapter.HandleAsync(chapter.Id);
        await handlers.Topics.HandleAsync(chapter.Id, new AcademicPageRequest());

        Assert.NotEmpty(handlers.Tree.ScopesSeen);
        Assert.All(handlers.Tree.ScopesSeen, scope => Assert.Equal([Class6, Class9], scope.Order()));
    }

    [Fact]
    public async Task WithoutAnyApprovedClass_EveryItemIs404_WithoutReadingTheTree()
    {
        var handlers = Handlers(ClassScope.None);
        var id = Guid.NewGuid();

        Assert.Equal(AcademicErrorCodes.SubjectNotFound, (await handlers.Subject.HandleAsync(id)).Error!.Code);
        Assert.Equal(AcademicErrorCodes.SubjectNotFound, (await handlers.Chapters.HandleAsync(id, new AcademicPageRequest())).Error!.Code);
        Assert.Equal(AcademicErrorCodes.ChapterNotFound, (await handlers.Chapter.HandleAsync(id)).Error!.Code);
        Assert.Equal(AcademicErrorCodes.ChapterNotFound, (await handlers.Topics.HandleAsync(id, new AcademicPageRequest())).Error!.Code);
        Assert.Equal(0, handlers.Tree.Calls);
    }

    [Fact]
    public async Task ASubjectOrChapterTheReaderDoesNotReturn_Is404_AndItsChildrenAreNeverListed()
    {
        var handlers = Handlers(Scope(Class6));

        Assert.Equal(AcademicErrorCodes.SubjectNotFound, (await handlers.Subject.HandleAsync(Guid.NewGuid())).Error!.Code);
        Assert.Equal(AcademicErrorCodes.SubjectNotFound, (await handlers.Chapters.HandleAsync(Guid.NewGuid(), new AcademicPageRequest())).Error!.Code);
        Assert.Equal(AcademicErrorCodes.ChapterNotFound, (await handlers.Chapter.HandleAsync(Guid.NewGuid())).Error!.Code);
        Assert.Equal(AcademicErrorCodes.ChapterNotFound, (await handlers.Topics.HandleAsync(Guid.NewGuid(), new AcademicPageRequest())).Error!.Code);
        Assert.Equal(0, handlers.Tree.ListCalls);
    }

    [Fact]
    public async Task Details_CarryTheClassGrade_AndTheChaptersSubject()
    {
        var handlers = Handlers(Scope(Class9));
        var subject = Subject(Class9);
        var chapter = new VisibleChapterRow(Guid.NewGuid(), [Text("bn", "অধ্যায়")], subject);
        handlers.Tree.Subjects[subject.Id] = subject;
        handlers.Tree.Chapters[chapter.Id] = chapter;

        var subjectDetail = (await handlers.Subject.HandleAsync(subject.Id)).Value;
        var chapterDetail = (await handlers.Chapter.HandleAsync(chapter.Id)).Value;

        Assert.Equal((short)9, subjectDetail.ClassGrade);
        Assert.Equal(["Science"], subjectDetail.Groups);
        Assert.Equal((subject.Id, Class9, (short)9), (chapterDetail.SubjectId, chapterDetail.ClassId, chapterDetail.ClassGrade));
        Assert.Equal("বিষয়", chapterDetail.SubjectText.Name);
    }

    [Fact]
    public void Shown_ForAVisibleItemWithoutAChainTranslation_FailsInsteadOfShowingAnything()
    {
        // The reader returns only items with a translation in the chain; an inconsistent row is a bug, never shown.
        Assert.Throws<InvalidOperationException>(() => StudentAcademicText.Shown([Text("fr", "Français")], English, "bn"));
    }

    // ---- Helpers ----

    private static ClassScope Scope(params Guid[] classes) => new(false, classes.ToHashSet());

    private static VisibleText Text(string language, string name) => new(language, name, null);

    private static VisibleSubjectRow Subject(Guid classId) => new(Guid.NewGuid(), classId, "bn", [SubjectGroup.Science], [Text("bn", "বিষয়")]);

    private static TestHandlers Handlers(ClassScope scope)
    {
        var studentScope = new StudentClassScope(new FakeClassAccess(scope), new FakeUser(SystemRoles.Student));
        var tree = new FakeTree();
        var languages = new AcademicLanguageContextProvider(new FakeSettings());
        return new TestHandlers(
            new ListMyClassesHandler(studentScope),
            new ListMySubjectsHandler(studentScope, tree, languages),
            new GetMySubjectHandler(studentScope, tree, languages),
            new ListMyChaptersHandler(studentScope, tree, languages),
            new GetMyChapterHandler(studentScope, tree, languages),
            new ListMyTopicsHandler(studentScope, tree, languages),
            tree);
    }

    private sealed record TestHandlers(
        ListMyClassesHandler Classes,
        ListMySubjectsHandler Subjects,
        GetMySubjectHandler Subject,
        ListMyChaptersHandler Chapters,
        GetMyChapterHandler Chapter,
        ListMyTopicsHandler Topics,
        FakeTree Tree);

    private sealed class FakeUser(string? role) : ICurrentUser
    {
        public Guid? UserId { get; } = role is null ? null : Guid.NewGuid();
        public Guid? SessionId { get; } = role is null ? null : Guid.NewGuid();
        public string? Role { get; } = role;
        public bool IsAuthenticated => Role is not null;
    }

    private sealed class FakeClassAccess(ClassScope? scope = null, Exception? failure = null) : IClassAccessService
    {
        public int Calls { get; private set; }

        public Task<ClassScope> GetScopeAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            return failure is null ? Task.FromResult(scope!) : Task.FromException<ClassScope>(failure);
        }

        public Task<bool> CanAccessClassAsync(Guid classId, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Student browsing uses the scope only.");
    }

    private sealed class FakeTree : IAcademicTreeReader
    {
        public Dictionary<Guid, VisibleSubjectRow> Subjects { get; } = [];

        public Dictionary<Guid, VisibleChapterRow> Chapters { get; } = [];

        public List<IReadOnlyCollection<Guid>> ScopesSeen { get; } = [];

        public int Calls { get; private set; }

        public int ListCalls { get; private set; }

        public Task<(IReadOnlyList<VisibleSubjectRow> Items, int TotalCount)> ListVisibleSubjectsAsync(
            Guid classId, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages, int page, int pageSize, CancellationToken cancellationToken = default) =>
            List<VisibleSubjectRow>(approvedClassIds);

        public Task<VisibleSubjectRow?> GetVisibleSubjectAsync(
            Guid subjectId, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages, CancellationToken cancellationToken = default)
        {
            Seen(approvedClassIds);
            return Task.FromResult(Subjects.GetValueOrDefault(subjectId));
        }

        public Task<(IReadOnlyList<VisibleNodeRow> Items, int TotalCount)> ListVisibleChaptersAsync(
            VisibleSubjectRow subject, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages, int page, int pageSize, CancellationToken cancellationToken = default) =>
            List<VisibleNodeRow>(approvedClassIds);

        public Task<VisibleChapterRow?> GetVisibleChapterAsync(
            Guid chapterId, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages, CancellationToken cancellationToken = default)
        {
            Seen(approvedClassIds);
            return Task.FromResult(Chapters.GetValueOrDefault(chapterId));
        }

        public Task<(IReadOnlyList<VisibleTopicRow> Items, int TotalCount)> ListVisibleTopicsAsync(
            VisibleChapterRow chapter, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages, int page, int pageSize, CancellationToken cancellationToken = default) =>
            List<VisibleTopicRow>(approvedClassIds);

        private Task<(IReadOnlyList<T> Items, int TotalCount)> List<T>(IReadOnlyCollection<Guid> approvedClassIds)
        {
            ListCalls++;
            Seen(approvedClassIds);
            return Task.FromResult<(IReadOnlyList<T>, int)>(([], 0));
        }

        private void Seen(IReadOnlyCollection<Guid> approvedClassIds)
        {
            Calls++;
            ScopesSeen.Add(approvedClassIds);
        }
    }

    private sealed class FakeSettings : ILocalizationSettingsReader
    {
        public Task<LocalizationSettings> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LocalizationSettings("bn", [new LanguageInfo("bn", "Bangla", "বাংলা"), new LanguageInfo("en", "English", "English")]));
    }
}
