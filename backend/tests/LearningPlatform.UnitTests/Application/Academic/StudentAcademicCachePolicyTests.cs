using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Academic.StudentBrowsing;
using LearningPlatform.Domain.Academic;

namespace LearningPlatform.UnitTests.Application.Academic;

/// <summary>
/// C.1b: the rules of the Student academic browsing cache. Keys carry every dimension that changes a result (format
/// version, generation, query, item, requested languages in order, page) and nothing about the Student; only the
/// Student page size and the pages a parent can fill are cacheable; a cached row is only returned for an approved class.
/// </summary>
public sealed class StudentAcademicCachePolicyTests
{
    private static readonly Guid Generation = new("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Other = new("22222222-2222-4222-8222-222222222222");
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);
    private static readonly string[] EnglishThenBangla = ["en", "bn"];

    [Fact]
    public void Keys_CarryTheVersionGenerationQueryItemLanguagesAndPage()
    {
        var subjects = StudentAcademicCachePolicy.SubjectsKey(Generation, Class6, EnglishThenBangla, 2);

        Assert.Equal($"lp:v1:academic:student:{Generation:N}:subjects:{Class6:N}:en,bn:p2:s20", subjects);
        Assert.Equal($"lp:v1:academic:student:{Generation:N}:subject:{Other:N}:en,bn", StudentAcademicCachePolicy.SubjectKey(Generation, Other, EnglishThenBangla));
        Assert.Equal($"lp:v1:academic:student:{Generation:N}:chapters:{Other:N}:bn:p1:s20", StudentAcademicCachePolicy.ChaptersKey(Generation, Other, ["bn"], 1));
        Assert.Equal($"lp:v1:academic:student:{Generation:N}:chapter:{Other:N}:bn", StudentAcademicCachePolicy.ChapterKey(Generation, Other, ["bn"]));
        Assert.Equal($"lp:v1:academic:student:{Generation:N}:topics:{Other:N}:bn:p5:s20", StudentAcademicCachePolicy.TopicsKey(Generation, Other, ["bn"], 5));
    }

    [Fact]
    public void Keys_DifferForEveryDimension()
    {
        var keys = new[]
        {
            StudentAcademicCachePolicy.SubjectsKey(Generation, Class6, EnglishThenBangla, 1),
            StudentAcademicCachePolicy.SubjectsKey(Other, Class6, EnglishThenBangla, 1), // another generation
            StudentAcademicCachePolicy.SubjectsKey(Generation, Class9, EnglishThenBangla, 1), // another class
            StudentAcademicCachePolicy.SubjectsKey(Generation, Class6, ["bn"], 1), // another language chain
            StudentAcademicCachePolicy.SubjectsKey(Generation, Class6, ["bn", "en"], 1), // the same languages, another order
            StudentAcademicCachePolicy.SubjectsKey(Generation, Class6, EnglishThenBangla, 2), // another page
            StudentAcademicCachePolicy.ChaptersKey(Generation, Class6, EnglishThenBangla, 1), // another query
        };

        Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Keys_NeverContainAStudentOrAnApprovedClassSet()
    {
        // The signatures take no Student, session, role or class set: the same visible rows are shared by every Student
        // who has the class. Two Students asking for the same subject in the same languages use the same key.
        var first = StudentAcademicCachePolicy.SubjectKey(Generation, Other, EnglishThenBangla);
        var second = StudentAcademicCachePolicy.SubjectKey(Generation, Other, EnglishThenBangla);

        Assert.Equal(first, second);
        Assert.DoesNotContain(Class6.ToString("N"), first, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Keys_RejectAnEmptyDimension(int which)
    {
        Assert.Throws<ArgumentException>(() => which == 0
            ? StudentAcademicCachePolicy.SubjectKey(Guid.Empty, Other, EnglishThenBangla)
            : StudentAcademicCachePolicy.SubjectKey(Generation, Other, []));
    }

    [Theory]
    [InlineData("en:x")]
    [InlineData("en,bn")]
    [InlineData(" ")]
    public void Keys_RejectALanguageThatCouldForgeADimension(string language)
    {
        Assert.Throws<ArgumentException>(() => StudentAcademicCachePolicy.SubjectKey(Generation, Other, [language]));
    }

    [Theory]
    [InlineData(1, 20, true)]
    [InlineData(5, 20, true)]
    [InlineData(6, 20, false)] // beyond the last page 100 children can fill
    [InlineData(0, 20, false)]
    [InlineData(1, 19, false)] // another page size is never cached
    [InlineData(1, 100, false)]
    public void IsCacheablePage_OnlyTheStudentPageSizeAndFillablePages(int page, int pageSize, bool expected)
    {
        Assert.Equal(expected, StudentAcademicCachePolicy.IsCacheablePage(page, pageSize));
        Assert.Equal(AcademicNode.MaxChildren / StudentAcademicCachePolicy.PageSize, StudentAcademicCachePolicy.MaxPage);
    }

    [Fact]
    public void HasUsableText_FollowsTheStudentFallbackChain()
    {
        // The requested languages (interface language, platform default), then the edition's primary language.
        Assert.True(StudentAcademicCachePolicy.HasUsableText([new VisibleText("en", "Numbers", null)], EnglishThenBangla, "bn"));
        Assert.True(StudentAcademicCachePolicy.HasUsableText([new VisibleText("bn", "সংখ্যা", null)], EnglishThenBangla, "bn"));
        Assert.True(StudentAcademicCachePolicy.HasUsableText([new VisibleText("en", "Numbers", null)], ["bn"], "en")); // the edition's language
        Assert.True(StudentAcademicCachePolicy.HasUsableText([new VisibleText("zz", "Other", null), new VisibleText("bn", "সংখ্যা", null)], ["bn"], "bn"));
    }

    [Fact]
    public void HasUsableText_IsFalse_WithoutATextInTheChain()
    {
        Assert.False(StudentAcademicCachePolicy.HasUsableText([new VisibleText("zz", "Unrelated", null)], EnglishThenBangla, "bn"));
        Assert.False(StudentAcademicCachePolicy.HasUsableText([new VisibleText("en", "", null)], EnglishThenBangla, "bn")); // no name
        Assert.False(StudentAcademicCachePolicy.HasUsableText([], EnglishThenBangla, "bn"));
        Assert.False(StudentAcademicCachePolicy.HasUsableText(null, EnglishThenBangla, "bn"));
        Assert.False(StudentAcademicCachePolicy.HasUsableText([new VisibleText("en", "Numbers", null)], EnglishThenBangla, null)); // no edition language
    }

    [Fact]
    public void AreKnownGroups_OnlyDefinedSubjectGroups()
    {
        Assert.True(StudentAcademicCachePolicy.AreKnownGroups([]));
        Assert.True(StudentAcademicCachePolicy.AreKnownGroups([SubjectGroup.Science, SubjectGroup.Humanities]));
        Assert.False(StudentAcademicCachePolicy.AreKnownGroups([SubjectGroup.Science, (SubjectGroup)999]));
        Assert.False(StudentAcademicCachePolicy.AreKnownGroups(null));
    }

    [Fact]
    public void Permits_OnlyAnApprovedClass()
    {
        Assert.True(StudentAcademicCachePolicy.Permits(Class6, [Class6, Class9]));
        Assert.False(StudentAcademicCachePolicy.Permits(Class6, [Class9]));
        Assert.False(StudentAcademicCachePolicy.Permits(Class6, []));
        Assert.False(StudentAcademicCachePolicy.Permits(Guid.Empty, [Guid.Empty]));
    }
}
