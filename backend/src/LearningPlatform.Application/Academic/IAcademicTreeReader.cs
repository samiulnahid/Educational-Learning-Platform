using LearningPlatform.Domain.Academic;

namespace LearningPlatform.Application.Academic;

/// <summary>
/// Reads of the <b>visible</b> academic tree for Student browsing (C.1a; the deferred L1 follow-up with its first
/// consumer). An item is visible when, in SQL:
/// <list type="bullet">
/// <item>its subject belongs to one of the <paramref name="approvedClassIds"/> passed in (the class scope is applied in
/// every query, before any item is read; the caller takes it from Security for the session's Student);</item>
/// <item>it and every ancestor are Published and not deleted, and the subject's edition is Active
/// (academic-structure.md §2);</item>
/// <item>it and every ancestor have a translation in the Student fallback chain: the requested languages or the
/// edition's primary language (decision B3). Only those translations are read.</item>
/// </list>
/// Counts and pages are computed over exactly these items, so <c>TotalCount</c> always matches what can be returned.
/// Every list is bounded by its page size; a topic carries at most <see cref="MaxSubtopicsPerTopic"/> subtopics.
/// Purpose-built (Decision I3): no tracking, projected, nothing cached.
/// </summary>
public interface IAcademicTreeReader
{
    /// <summary>The most subtopics returned with one topic: the per-parent child limit of the academic structure.</summary>
    public const int MaxSubtopicsPerTopic = AcademicNode.MaxChildren;

    /// <summary>The visible subjects of a class in display order, paged.</summary>
    Task<(IReadOnlyList<VisibleSubjectRow> Items, int TotalCount)> ListVisibleSubjectsAsync(
        Guid classId, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages, int page, int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>A visible subject, or <c>null</c> (also when it is outside the approved classes).</summary>
    Task<VisibleSubjectRow?> GetVisibleSubjectAsync(
        Guid subjectId, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages,
        CancellationToken cancellationToken = default);

    /// <summary>The visible chapters of a visible subject in display order, paged.</summary>
    Task<(IReadOnlyList<VisibleNodeRow> Items, int TotalCount)> ListVisibleChaptersAsync(
        VisibleSubjectRow subject, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages, int page, int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>A visible chapter with its visible subject, or <c>null</c> (also when it is outside the approved classes).</summary>
    Task<VisibleChapterRow?> GetVisibleChapterAsync(
        Guid chapterId, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The visible topics of a visible chapter in display order, paged, each with its visible subtopics in display order
    /// (at most <see cref="MaxSubtopicsPerTopic"/>).
    /// </summary>
    Task<(IReadOnlyList<VisibleTopicRow> Items, int TotalCount)> ListVisibleTopicsAsync(
        VisibleChapterRow chapter, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages, int page, int pageSize,
        CancellationToken cancellationToken = default);
}

/// <summary>A translation in the Student fallback chain (no version or audit columns).</summary>
public sealed record VisibleText(string LanguageCode, string Name, string? Description);

/// <summary>A visible subject.</summary>
public sealed record VisibleSubjectRow(
    Guid Id,
    Guid ClassId,
    string EditionPrimaryLanguage,
    IReadOnlyList<SubjectGroup> Groups,
    IReadOnlyList<VisibleText> Texts);

/// <summary>A visible chapter or subtopic.</summary>
public sealed record VisibleNodeRow(Guid Id, IReadOnlyList<VisibleText> Texts);

/// <summary>A visible chapter and its (visible) subject.</summary>
public sealed record VisibleChapterRow(Guid Id, IReadOnlyList<VisibleText> Texts, VisibleSubjectRow Subject);

/// <summary>A visible topic with its visible subtopics in display order.</summary>
public sealed record VisibleTopicRow(Guid Id, IReadOnlyList<VisibleText> Texts, IReadOnlyList<VisibleNodeRow> Subtopics);

/// <summary>
/// L7a: the whole visible tree of one class in a single read (subjects, chapters, topics and the ids of their subtopics,
/// in display order), with exactly the visibility of <see cref="IAcademicTreeReader"/>: the class must be one of the
/// <c>approvedClassIds</c>, and every node and each ancestor Published, not deleted, of an Active edition, with a
/// translation in the requested languages or its edition's primary language. Only those translations are read.
/// Not cached (a per-Student progress view reads it once per request). Purpose-built (Decision I3).
/// </summary>
public interface IVisibleClassTreeReader
{
    Task<IReadOnlyList<VisibleTreeSubject>> GetVisibleTreeAsync(
        Guid classId, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages,
        CancellationToken cancellationToken = default);
}

/// <summary>A visible subject of the tree, with its edition's primary language and its visible chapters.</summary>
public sealed record VisibleTreeSubject(Guid Id, string EditionPrimaryLanguage, IReadOnlyList<VisibleText> Texts, IReadOnlyList<VisibleTreeChapter> Chapters);

/// <summary>A visible chapter of the tree and its visible topics.</summary>
public sealed record VisibleTreeChapter(Guid Id, IReadOnlyList<VisibleText> Texts, IReadOnlyList<VisibleTreeTopic> Topics);

/// <summary>A visible topic of the tree and the ids of its visible subtopics.</summary>
public sealed record VisibleTreeTopic(Guid Id, IReadOnlyList<VisibleText> Texts, IReadOnlyList<Guid> SubtopicIds);
