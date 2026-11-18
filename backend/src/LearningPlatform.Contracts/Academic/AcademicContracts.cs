namespace LearningPlatform.Contracts.Academic;

// ---- Responses (L1-B §9) ----------------------------------------------------------------------------------------

/// <summary>A curriculum edition (reference data; written only by migrations).</summary>
public sealed record CurriculumEditionResponse(
    Guid Id,
    string Code,
    string Label,
    string Board,
    string Stream,
    string PrimaryLanguageCode,
    string Status,
    bool IsProvisional,
    string? OfficialTitle,
    int? OfficialYear);

/// <summary>Non-deleted subjects of a class by status.</summary>
public sealed record SubjectCountsResponse(int Draft, int Published, int Archived);

/// <summary>One of the fixed classes 5–12. Its name is an interface label by grade.</summary>
public sealed record ClassSummaryResponse(Guid Id, int Grade, bool SupportsGroups, SubjectCountsResponse SubjectCounts);

/// <summary>
/// An academic item in an admin list. <c>Name</c> is shown in the interface language, else the platform default,
/// else the edition's primary language, else any existing translation (<c>IsNameFallback</c> when it is not the
/// interface language; <c>null</c> without any translation). <c>Visibility</c> is <c>Visible</c>,
/// <c>HiddenByAncestor</c> or <c>NotPublished</c>. <c>Version</c> is opaque: send it back unchanged.
/// </summary>
public sealed record AcademicNodeSummaryResponse(
    Guid Id,
    string Kind,
    Guid? ParentId,
    Guid ClassId,
    Guid EditionId,
    string? Code,
    IReadOnlyList<string> Groups,
    int DisplayOrder,
    string Status,
    string Visibility,
    string? Name,
    string? NameLanguage,
    bool IsNameFallback,
    IReadOnlyList<string> TranslationLanguages,
    IReadOnlyList<string> MissingLanguages,
    IReadOnlyList<string> RequiredMissing,
    int ChildCount,
    string Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

/// <summary>One content translation; <c>Version</c> is the translation's own opaque version.</summary>
public sealed record AcademicTranslationResponse(string LanguageCode, string Name, string? Description, string Version);

/// <summary>An ancestor of an item (empty for subjects: a class is not an item).</summary>
public sealed record AcademicAncestorResponse(string Kind, Guid Id, string? Name);

/// <summary>An academic item with its translations and publishing times.</summary>
public sealed record AcademicNodeDetailResponse(
    AcademicNodeSummaryResponse Node,
    IReadOnlyList<AcademicTranslationResponse> Translations,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? FirstPublishedAt,
    IReadOnlyList<AcademicAncestorResponse> Ancestors);

// ---- Requests ---------------------------------------------------------------------------------------------------

/// <summary>Query of the edition list: <c>page</c> from 1, <c>pageSize</c> 1–100 (default 20).</summary>
public sealed record AcademicPageRequest
{
    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

/// <summary>Query of the class list; <c>editionId</c> limits the subject counts to one edition.</summary>
public sealed record ClassListRequest
{
    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;

    public Guid? EditionId { get; set; }
}

/// <summary>
/// Query of a class's subject list, always in display order. Filters: <c>editionId</c>, <c>status</c>
/// (<c>Draft</c>, <c>Published</c>, <c>Archived</c>), <c>group</c> (<c>Science</c>, <c>BusinessStudies</c>,
/// <c>Humanities</c>; subjects of that group, not common ones) and <c>missingLanguage</c> (subjects without a
/// translation in that language).
/// </summary>
public sealed record SubjectListRequest
{
    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;

    public Guid? EditionId { get; set; }

    public string? Status { get; set; }

    public string? Group { get; set; }

    public string? MissingLanguage { get; set; }
}

/// <summary>One translation in a create request.</summary>
public sealed record AcademicTranslationInput(string LanguageCode, string Name, string? Description);

/// <summary>A new Draft subject at the end of its class's list. No group means common to every group.</summary>
public sealed record CreateSubjectRequest(
    Guid EditionId,
    string Code,
    IReadOnlyList<string>? Groups,
    IReadOnlyList<AcademicTranslationInput> Translations);

/// <summary>The subject's code and groups. The class and the edition can never change.</summary>
public sealed record UpdateSubjectRequest(string Code, IReadOnlyList<string> Groups, string Version);

/// <summary>Adds (no <c>Version</c>) or replaces (the translation's <c>Version</c>) one translation.</summary>
public sealed record SaveAcademicTranslationRequest(string Name, string? Description, string? Version);

/// <summary>The item's current version, for lifecycle operations.</summary>
public sealed record AcademicVersionRequest(string Version);

/// <summary>The version query of a delete.</summary>
public sealed record AcademicVersionQuery
{
    public string? Version { get; set; }
}

/// <summary>One item of a reorder: its id and current version.</summary>
public sealed record AcademicReorderItem(Guid Id, string Version);

/// <summary>Every non-deleted subject of the class and edition (Archived ones included), in the new order.</summary>
public sealed record ReorderSubjectsRequest(Guid EditionId, IReadOnlyList<AcademicReorderItem> Items);

// ---- Chapters, topics and subtopics (L1.2b) ----------------------------------------------------------------------

/// <summary>
/// Query of a child list (a subject's chapters, a chapter's topics, a topic's subtopics), always in display order.
/// Filters: <c>status</c> and <c>missingLanguage</c> (an enabled language without a translation).
/// </summary>
public sealed record AcademicNodeListRequest
{
    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;

    public string? Status { get; set; }

    public string? MissingLanguage { get; set; }
}

/// <summary>A new Draft chapter, topic or subtopic at the end of its parent's list.</summary>
public sealed record CreateAcademicNodeRequest(IReadOnlyList<AcademicTranslationInput> Translations);

/// <summary>Every non-deleted child of the parent (Archived ones included), in the new order.</summary>
public sealed record ReorderAcademicNodesRequest(IReadOnlyList<AcademicReorderItem> Items);

/// <summary>The content language in a translation route (<c>…/translations/{languageCode}</c>); validated as an enabled language.</summary>
public sealed record AcademicLanguageRoute
{
    public string LanguageCode { get; set; } = string.Empty;
}
