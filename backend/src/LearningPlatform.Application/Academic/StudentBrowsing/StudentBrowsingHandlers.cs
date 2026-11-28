using LearningPlatform.Application.Academic.Common;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Academic.StudentBrowsing;

/// <summary>
/// The class scope of Student browsing (C.1a): only the signed-in Student's own approved classes, resolved from the
/// session by Security's <see cref="IClassAccessService"/> on every request (approved access, an active account, a
/// confirmed email; otherwise none). Defence in depth behind the <c>StudentOnly</c> policy: any other role, and an
/// all-classes scope (SuperAdmin only), give no class, so the default is to show nothing.
/// </summary>
public sealed class StudentClassScope(IClassAccessService classAccess, ICurrentUser currentUser)
{
    public async Task<IReadOnlySet<Guid>> GetApprovedClassIdsAsync(CancellationToken cancellationToken = default)
    {
        if (!string.Equals(currentUser.Role, SystemRoles.Student, StringComparison.Ordinal))
        {
            return new HashSet<Guid>();
        }

        var scope = await classAccess.GetScopeAsync(cancellationToken);
        return scope.AllClasses ? new HashSet<Guid>() : scope.ClassIds;
    }
}

/// <summary>The shown text of a visible item for a Student (decision B3, without the administrators' "any" step).</summary>
public static class StudentAcademicText
{
    /// <summary>The languages to read: the interface language and the platform default (the reader adds the edition's).</summary>
    public static IReadOnlyCollection<string> RequestedLanguages(AcademicLanguageContext context) =>
        new[] { context.InterfaceLanguage, context.PlatformDefault }.Distinct(StringComparer.Ordinal).ToArray();

    /// <summary>
    /// The interface language, then the platform default, then the edition's primary language; <c>null</c> when none
    /// exists. The reader returns only items that have one, so a visible item always has a text.
    /// </summary>
    public static StudentAcademicTextResponse? Choose(
        IReadOnlyList<VisibleText> texts, AcademicLanguageContext context, string editionPrimaryLanguage)
    {
        foreach (var language in new[] { context.InterfaceLanguage, context.PlatformDefault, editionPrimaryLanguage })
        {
            var match = texts.FirstOrDefault(text => text.LanguageCode == language);
            if (match is not null)
            {
                return new StudentAcademicTextResponse(match.Name, match.Description, match.LanguageCode, match.LanguageCode != context.InterfaceLanguage);
            }
        }

        return null;
    }

    /// <summary>Like <see cref="Choose"/>, for an item the reader returned as visible (it always has a text in the chain).</summary>
    internal static StudentAcademicTextResponse Shown(IReadOnlyList<VisibleText> texts, AcademicLanguageContext context, string editionPrimaryLanguage) =>
        Choose(texts, context, editionPrimaryLanguage)
            ?? throw new InvalidOperationException("A visible academic item has no translation in the Student fallback chain.");

    internal static short GradeOf(Guid classId) =>
        AcademicReferenceData.Classes.Single(schoolClass => schoolClass.Id == classId).Grade;
}

/// <summary>
/// <c>GET /me/academic/classes</c>: the signed-in Student's approved classes in grade order. No approved class (or an
/// unconfirmed email, or an account that is not usable) is an empty list, never an error.
/// </summary>
public sealed class ListMyClassesHandler(StudentClassScope studentScope)
{
    public async Task<PagedResponse<StudentClassResponse>> HandleAsync(AcademicPageRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        var classes = AcademicReferenceData.Classes
            .Where(schoolClass => approved.Contains(schoolClass.Id))
            .OrderBy(schoolClass => schoolClass.Grade)
            .ToArray();
        return new PagedResponse<StudentClassResponse>(
            classes.Skip((request.Page - 1) * request.PageSize).Take(request.PageSize)
                .Select(schoolClass => new StudentClassResponse(schoolClass.Id, schoolClass.Grade))
                .ToArray(),
            request.Page,
            request.PageSize,
            classes.Length);
    }
}

/// <summary>
/// <c>GET /me/academic/classes/{classId}/subjects</c>: the visible subjects of one of the Student's approved classes,
/// paged. Any other class is <c>404 academic.class.not_found</c>.
/// </summary>
public sealed class ListMySubjectsHandler(StudentClassScope studentScope, IAcademicTreeReader tree, AcademicLanguageContextProvider languageContext)
{
    public async Task<Result<PagedResponse<StudentSubjectResponse>>> HandleAsync(
        Guid classId, AcademicPageRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (!approved.Contains(classId))
        {
            return AcademicErrors.ClassNotFound;
        }

        var languages = await languageContext.GetAsync(cancellationToken);
        var (items, total) = await tree.ListVisibleSubjectsAsync(
            classId, approved, StudentAcademicText.RequestedLanguages(languages), request.Page, request.PageSize, cancellationToken);
        return new PagedResponse<StudentSubjectResponse>(
            items.Select(row => new StudentSubjectResponse(
                row.Id, row.ClassId, StudentAcademicText.Shown(row.Texts, languages, row.EditionPrimaryLanguage), Groups(row))).ToArray(),
            request.Page,
            request.PageSize,
            total);
    }

    internal static string[] Groups(VisibleSubjectRow row) => row.Groups.Select(group => group.ToString()).ToArray();
}

/// <summary>
/// <c>GET /me/academic/subjects/{subjectId}</c>: a visible subject of one of the Student's approved classes. Missing,
/// hidden or in another class: <c>404 academic.subject.not_found</c>, the same answer in every case.
/// </summary>
public sealed class GetMySubjectHandler(StudentClassScope studentScope, IAcademicTreeReader tree, AcademicLanguageContextProvider languageContext)
{
    public async Task<Result<StudentSubjectDetailResponse>> HandleAsync(Guid subjectId, CancellationToken cancellationToken = default)
    {
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (approved.Count == 0)
        {
            return AcademicErrors.SubjectNotFound;
        }

        var languages = await languageContext.GetAsync(cancellationToken);
        if (await tree.GetVisibleSubjectAsync(subjectId, approved, StudentAcademicText.RequestedLanguages(languages), cancellationToken) is not { } row)
        {
            return AcademicErrors.SubjectNotFound;
        }

        return new StudentSubjectDetailResponse(
            row.Id,
            row.ClassId,
            StudentAcademicText.GradeOf(row.ClassId),
            StudentAcademicText.Shown(row.Texts, languages, row.EditionPrimaryLanguage),
            ListMySubjectsHandler.Groups(row));
    }
}

/// <summary>
/// <c>GET /me/academic/subjects/{subjectId}/chapters</c>: the visible chapters of a visible subject, paged. The subject
/// must be visible to the Student: otherwise <c>404 academic.subject.not_found</c>.
/// </summary>
public sealed class ListMyChaptersHandler(StudentClassScope studentScope, IAcademicTreeReader tree, AcademicLanguageContextProvider languageContext)
{
    public async Task<Result<PagedResponse<StudentChapterResponse>>> HandleAsync(
        Guid subjectId, AcademicPageRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (approved.Count == 0)
        {
            return AcademicErrors.SubjectNotFound;
        }

        var languages = await languageContext.GetAsync(cancellationToken);
        var requested = StudentAcademicText.RequestedLanguages(languages);
        if (await tree.GetVisibleSubjectAsync(subjectId, approved, requested, cancellationToken) is not { } subject)
        {
            return AcademicErrors.SubjectNotFound;
        }

        var (items, total) = await tree.ListVisibleChaptersAsync(subject, approved, requested, request.Page, request.PageSize, cancellationToken);
        return new PagedResponse<StudentChapterResponse>(
            items.Select(row => new StudentChapterResponse(row.Id, StudentAcademicText.Shown(row.Texts, languages, subject.EditionPrimaryLanguage))).ToArray(),
            request.Page,
            request.PageSize,
            total);
    }
}

/// <summary>
/// <c>GET /me/academic/chapters/{chapterId}</c>: a visible chapter of one of the Student's approved classes with its
/// subject and class. Missing, hidden or in another class: <c>404 academic.chapter.not_found</c>.
/// </summary>
public sealed class GetMyChapterHandler(StudentClassScope studentScope, IAcademicTreeReader tree, AcademicLanguageContextProvider languageContext)
{
    public async Task<Result<StudentChapterDetailResponse>> HandleAsync(Guid chapterId, CancellationToken cancellationToken = default)
    {
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (approved.Count == 0)
        {
            return AcademicErrors.ChapterNotFound;
        }

        var languages = await languageContext.GetAsync(cancellationToken);
        if (await tree.GetVisibleChapterAsync(chapterId, approved, StudentAcademicText.RequestedLanguages(languages), cancellationToken) is not { } chapter)
        {
            return AcademicErrors.ChapterNotFound;
        }

        var primary = chapter.Subject.EditionPrimaryLanguage;
        return new StudentChapterDetailResponse(
            chapter.Id,
            StudentAcademicText.Shown(chapter.Texts, languages, primary),
            chapter.Subject.Id,
            StudentAcademicText.Shown(chapter.Subject.Texts, languages, primary),
            chapter.Subject.ClassId,
            StudentAcademicText.GradeOf(chapter.Subject.ClassId));
    }
}

/// <summary>
/// <c>GET /me/academic/chapters/{chapterId}/topics</c>: the visible topics of a visible chapter, paged, each with its
/// visible subtopics (at most <see cref="IAcademicTreeReader.MaxSubtopicsPerTopic"/>). The chapter must be visible to
/// the Student: otherwise <c>404 academic.chapter.not_found</c>.
/// </summary>
public sealed class ListMyTopicsHandler(StudentClassScope studentScope, IAcademicTreeReader tree, AcademicLanguageContextProvider languageContext)
{
    public async Task<Result<PagedResponse<StudentTopicResponse>>> HandleAsync(
        Guid chapterId, AcademicPageRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (approved.Count == 0)
        {
            return AcademicErrors.ChapterNotFound;
        }

        var languages = await languageContext.GetAsync(cancellationToken);
        var requested = StudentAcademicText.RequestedLanguages(languages);
        if (await tree.GetVisibleChapterAsync(chapterId, approved, requested, cancellationToken) is not { } chapter)
        {
            return AcademicErrors.ChapterNotFound;
        }

        var primary = chapter.Subject.EditionPrimaryLanguage;
        var (items, total) = await tree.ListVisibleTopicsAsync(chapter, approved, requested, request.Page, request.PageSize, cancellationToken);
        return new PagedResponse<StudentTopicResponse>(
            items.Select(topic => new StudentTopicResponse(
                topic.Id,
                StudentAcademicText.Shown(topic.Texts, languages, primary),
                topic.Subtopics.Select(subtopic => new StudentSubtopicResponse(subtopic.Id, StudentAcademicText.Shown(subtopic.Texts, languages, primary))).ToArray()))
                .ToArray(),
            request.Page,
            request.PageSize,
            total);
    }
}
