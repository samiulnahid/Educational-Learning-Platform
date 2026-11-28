using LearningPlatform.Domain.Academic;

namespace LearningPlatform.Application.Academic.StudentBrowsing;

/// <summary>
/// What the Student academic browsing cache (C.1b) may store, and under which key. Pure rules, no I/O: the
/// Infrastructure decorator around <see cref="IAcademicTreeReader"/> applies them.
/// <list type="bullet">
/// <item>Only the visible academic rows are cached: results that are the same for every Student who has the class.
/// Keys never contain a Student, a session, a role or an approved-class set. Authorization is not cached: the class
/// scope is resolved from Security on every request, and every cache hit is checked again against it
/// (<see cref="Permits(Guid, IReadOnlyCollection{Guid})"/>).</item>
/// <item>Never cached: not-found or out-of-scope answers, and pages other than the frontend's page size
/// (<see cref="PageSize"/>) or beyond the last page a parent can fill (<see cref="MaxPage"/>).</item>
/// <item>Every key has the format version, the PostgreSQL generation token, the query, the item id, the requested
/// languages in order (interface language, platform default) and, for lists, the page.</item>
/// </list>
/// </summary>
public static class StudentAcademicCachePolicy
{
    /// <summary>The cache format version; bump it whenever a cached shape changes.</summary>
    public const string FormatVersion = "v1";

    /// <summary>The only cached page size: the Student pages' (frontend <c>STUDENT_PAGE_SIZE</c>).</summary>
    public const int PageSize = 20;

    /// <summary>The last page a parent can fill at <see cref="PageSize"/> (at most <see cref="AcademicNode.MaxChildren"/> children).</summary>
    public const int MaxPage = (AcademicNode.MaxChildren + PageSize - 1) / PageSize;

    private const string Prefix = "lp:" + FormatVersion + ":academic:student";

    /// <summary>Whether a list page may be cached: exactly <see cref="PageSize"/> items per page, pages 1 to <see cref="MaxPage"/>.</summary>
    public static bool IsCacheablePage(int page, int pageSize) => pageSize == PageSize && page is >= 1 and <= MaxPage;

    /// <summary>Whether a cached row of <paramref name="classId"/> may be returned to a Student with these approved classes.</summary>
    public static bool Permits(Guid classId, IReadOnlyCollection<Guid> approvedClassIds)
    {
        ArgumentNullException.ThrowIfNull(approvedClassIds);
        return classId != Guid.Empty && approvedClassIds.Contains(classId);
    }

    /// <summary>
    /// Whether a cached item can be shown: it has at least one text in the Student fallback chain that
    /// <see cref="StudentAcademicText.Choose"/> searches, namely the requested languages (interface language, then
    /// platform default; <see cref="StudentAcademicText.RequestedLanguages"/>) and then the edition's primary language.
    /// The database reader only returns such items, so a cached item without one is malformed and must be a miss (it
    /// would otherwise make the handler fail).
    /// </summary>
    public static bool HasUsableText(IReadOnlyList<VisibleText>? texts, IReadOnlyCollection<string> languages, string? editionPrimaryLanguage)
    {
        ArgumentNullException.ThrowIfNull(languages);
        return texts is { Count: > 0 }
            && !string.IsNullOrEmpty(editionPrimaryLanguage)
            && texts.Any(text => text is { LanguageCode: { Length: > 0 } code, Name: { Length: > 0 } }
                && (languages.Contains(code, StringComparer.Ordinal) || string.Equals(code, editionPrimaryLanguage, StringComparison.Ordinal)));
    }

    /// <summary>Whether every cached subject group is a defined <see cref="SubjectGroup"/> (an unknown value is a miss).</summary>
    public static bool AreKnownGroups(IReadOnlyList<SubjectGroup>? groups) =>
        groups is not null && groups.All(Enum.IsDefined);

    public static string SubjectsKey(Guid generation, Guid classId, IReadOnlyCollection<string> languages, int page) =>
        ListKey(generation, "subjects", classId, languages, page);

    public static string SubjectKey(Guid generation, Guid subjectId, IReadOnlyCollection<string> languages) =>
        ItemKey(generation, "subject", subjectId, languages);

    public static string ChaptersKey(Guid generation, Guid subjectId, IReadOnlyCollection<string> languages, int page) =>
        ListKey(generation, "chapters", subjectId, languages, page);

    public static string ChapterKey(Guid generation, Guid chapterId, IReadOnlyCollection<string> languages) =>
        ItemKey(generation, "chapter", chapterId, languages);

    public static string TopicsKey(Guid generation, Guid chapterId, IReadOnlyCollection<string> languages, int page) =>
        ListKey(generation, "topics", chapterId, languages, page);

    private static string ItemKey(Guid generation, string query, Guid id, IReadOnlyCollection<string> languages) =>
        $"{Prefix}:{Token(generation)}:{query}:{Token(id)}:{Languages(languages)}";

    private static string ListKey(Guid generation, string query, Guid id, IReadOnlyCollection<string> languages, int page) =>
        $"{ItemKey(generation, query, id, languages)}:p{page}:s{PageSize}";

    private static string Token(Guid value) =>
        value == Guid.Empty ? throw new ArgumentException("An empty id is not a cache key dimension.", nameof(value)) : value.ToString("N");

    private static string Languages(IReadOnlyCollection<string> languages)
    {
        ArgumentNullException.ThrowIfNull(languages);
        if (languages.Count == 0 || languages.Any(language => string.IsNullOrWhiteSpace(language) || language.Contains(':') || language.Contains(',')))
        {
            throw new ArgumentException("The requested languages must be non-empty language codes.", nameof(languages));
        }

        return string.Join(",", languages);
    }
}
