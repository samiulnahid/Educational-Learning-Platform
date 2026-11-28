namespace LearningPlatform.Contracts.Academic;

// Student academic browsing (C.1a, L1 decision B4; owner scope 2026-11-25): the published structure of the signed-in
// Student's approved classes, names and metadata only, loaded level by level (classes → subjects → chapters → topics
// with their subtopics) so that every response is bounded. Never statuses, versions, timestamps, codes used only by
// administrators, or translations other than the one shown.

/// <summary>One of the signed-in Student's approved classes.</summary>
public sealed record StudentClassResponse(Guid Id, short Grade);

/// <summary>
/// The name shown for a visible item, in the first available language of: the interface language, the platform
/// default, the edition's primary language (decision B3; never another item's text). <c>Language</c> is the language
/// of the shown text; <c>IsFallback</c> is true when it is not the interface language.
/// </summary>
public sealed record StudentAcademicTextResponse(string Name, string? Description, string Language, bool IsFallback);

/// <summary>A visible subject in a class's subject list; <c>Groups</c> only for Classes 9–12.</summary>
public sealed record StudentSubjectResponse(
    Guid Id,
    Guid ClassId,
    StudentAcademicTextResponse Text,
    IReadOnlyList<string> Groups);

/// <summary>One visible subject, with its class grade for the page heading and breadcrumb.</summary>
public sealed record StudentSubjectDetailResponse(
    Guid Id,
    Guid ClassId,
    short ClassGrade,
    StudentAcademicTextResponse Text,
    IReadOnlyList<string> Groups);

/// <summary>A visible chapter in a subject's chapter list.</summary>
public sealed record StudentChapterResponse(Guid Id, StudentAcademicTextResponse Text);

/// <summary>One visible chapter, with its subject and class for the page heading and breadcrumb.</summary>
public sealed record StudentChapterDetailResponse(
    Guid Id,
    StudentAcademicTextResponse Text,
    Guid SubjectId,
    StudentAcademicTextResponse SubjectText,
    Guid ClassId,
    short ClassGrade);

/// <summary>A visible subtopic (it and every ancestor are published).</summary>
public sealed record StudentSubtopicResponse(Guid Id, StudentAcademicTextResponse Text);

/// <summary>
/// A visible topic in a chapter's topic list, with its visible subtopics in display order (at most 100, the per-parent
/// child limit of the academic structure).
/// </summary>
public sealed record StudentTopicResponse(Guid Id, StudentAcademicTextResponse Text, IReadOnlyList<StudentSubtopicResponse> Subtopics);
