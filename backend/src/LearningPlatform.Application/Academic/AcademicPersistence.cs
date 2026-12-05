using LearningPlatform.Domain.Academic;

namespace LearningPlatform.Application.Academic;

/// <summary>
/// Writes of the academic structure (Decision I3; L1-B §10). Implemented in Infrastructure with EF Core. Every method
/// runs inside <c>ITransactionRunner</c>; staged changes are saved with the audit event when the transaction commits.
/// L1.2a holds the subject methods; L1.2b adds the lower levels. Rules for callers:
/// <list type="bullet">
/// <item><b>Locking:</b> every subject write first takes the class lock (<see cref="LockClassAsync"/>), so the writes of
/// one class run one after another (codes, order, child limits and versions are then decided on committed data).</item>
/// <item><b>Loading:</b> <see cref="GetSubjectForUpdateAsync"/> loads the subject WITH its translations and groups.
/// <c>SetTranslation</c> decides between add and update from the loaded translations, and <c>RemoveTranslation</c>
/// finds only loaded ones: on an item loaded without them, a removal returns <c>null</c> and an "update" would add a
/// duplicate (L1.1a F3).</item>
/// <item><b>Removed children:</b> every translation or group assignment returned by <c>RemoveTranslation</c> or
/// <c>SetGroups</c> is passed to <see cref="DeleteTranslation"/> or <see cref="DeleteGroupAssignments"/> in the same
/// unit of work (L1.1a convention; EF Core would also delete a removed tracked row on save by itself).</item>
/// <item>Academic items are never hard-deleted; nothing here deletes one.</item>
/// </list>
/// </summary>
public interface IAcademicNodeRepository
{
    /// <summary>
    /// Takes the class's transaction-scoped advisory lock, held until the transaction ends (M1, decision D2;
    /// backend-architecture.md section 8.1.15: no row lock on <c>academic.classes</c>); <c>false</c> when the class
    /// does not exist. It is the one lock of every academic write of the class (subjects and everything below them):
    /// those writes run one after another, while inserts elsewhere that only reference the class by foreign key (for
    /// example S4's class assignments) are not blocked, because the advisory lock does not conflict with their
    /// <c>KEY SHARE</c> lock (L1.2b, review L1).
    /// </summary>
    Task<bool> LockClassAsync(Guid classId, CancellationToken cancellationToken = default);

    Task<Class?> GetClassAsync(Guid classId, CancellationToken cancellationToken = default);

    Task<CurriculumEdition?> GetEditionAsync(Guid editionId, CancellationToken cancellationToken = default);

    /// <summary>The class of a non-deleted subject (read before taking the class lock); <c>null</c> when there is none.</summary>
    Task<Guid?> GetSubjectClassIdAsync(Guid subjectId, CancellationToken cancellationToken = default);

    /// <summary>A non-deleted subject, tracked, WITH its translations and groups (see the remarks above).</summary>
    Task<Subject?> GetSubjectForUpdateAsync(Guid subjectId, CancellationToken cancellationToken = default);

    /// <summary>The non-deleted subjects of a class and edition (Archived included), tracked, in display order.</summary>
    Task<IReadOnlyList<Subject>> GetSubjectsForReorderAsync(Guid classId, Guid editionId, CancellationToken cancellationToken = default);

    /// <summary>The number of non-deleted subjects of a class and edition.</summary>
    Task<int> CountSubjectsAsync(Guid classId, Guid editionId, CancellationToken cancellationToken = default);

    /// <summary>The position after the last non-deleted subject of a class and edition (1 when there is none).</summary>
    Task<int> NextSubjectDisplayOrderAsync(Guid classId, Guid editionId, CancellationToken cancellationToken = default);

    /// <summary>Whether another non-deleted subject of the class and edition has <paramref name="code"/>.</summary>
    Task<bool> SubjectCodeExistsAsync(Guid editionId, Guid classId, string code, Guid? excludeSubjectId, CancellationToken cancellationToken = default);

    /// <summary>Whether a non-deleted chapter belongs to the subject.</summary>
    Task<bool> SubjectHasChildrenAsync(Guid subjectId, CancellationToken cancellationToken = default);

    void AddSubject(Subject subject);

    // ---- Chapters, topics and subtopics (L1.2b) ----

    /// <summary>
    /// Where a non-deleted chapter, topic or subtopic sits: its class and edition (through its subject) and its parent.
    /// Read before taking the class lock (the class of an item never changes); <c>null</c> when it does not exist.
    /// </summary>
    Task<NodeLocation?> GetNodeLocationAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default);

    /// <summary>A non-deleted item of any level, untracked (for the parent's state).</summary>
    Task<AcademicNode?> GetNodeAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default);

    /// <summary>A non-deleted chapter, topic or subtopic, tracked, WITH its translations (see the remarks above).</summary>
    Task<AcademicNode?> GetNodeForUpdateAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default);

    /// <summary>The non-deleted children of <paramref name="childKind"/> under a parent (Archived included), tracked, in display order.</summary>
    Task<IReadOnlyList<AcademicNode>> GetChildrenForReorderAsync(AcademicNodeKind childKind, Guid parentId, CancellationToken cancellationToken = default);

    Task<int> CountChildrenAsync(AcademicNodeKind childKind, Guid parentId, CancellationToken cancellationToken = default);

    /// <summary>The position after the parent's last non-deleted child (1 when there is none).</summary>
    Task<int> NextChildDisplayOrderAsync(AcademicNodeKind childKind, Guid parentId, CancellationToken cancellationToken = default);

    /// <summary>Whether a non-deleted item lies directly below the item (always <c>false</c> for a subtopic).</summary>
    Task<bool> HasChildrenAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default);

    void AddNode(AcademicNode node);

    /// <summary>
    /// Whether the item or ANY of its ancestors up to its subject is Archived (owner Rule A, L1.2b.1): used for the
    /// parent of a create and of a publish or restore. Read under the class lock, so it decides on committed state.
    /// </summary>
    Task<bool> IsSelfOrAncestorArchivedAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default);

    /// <summary>Deletes a translation returned by <c>RemoveTranslation</c> (explicitly; never the item).</summary>
    void DeleteTranslation(AcademicTranslation translation);

    /// <summary>Deletes the assignments returned by <c>Subject.SetGroups</c>.</summary>
    void DeleteGroupAssignments(IEnumerable<SubjectGroupAssignment> assignments);

    /// <summary>
    /// Writes the item's row even when only its children changed (its groups), so its version changes and a later
    /// request with the old version is refused.
    /// </summary>
    void MarkChanged(AcademicNode node);
}

/// <summary>
/// Learning content that refers to academic items registers one of these (L2–L9); deleting an item asks every
/// registered check. None exists in L1.
/// </summary>
public interface IAcademicReferenceCheck
{
    Task<bool> IsReferencedAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default);
}

/// <summary>Read-only academic queries for the admin API: no tracking, projected, nothing cached (L1-B §12, B4).</summary>
public interface IAcademicReadQueries
{
    Task<(IReadOnlyList<CurriculumEdition> Items, int TotalCount)> ListEditionsAsync(int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>The classes within the scope, in grade order, with their subject counts (one edition or all).</summary>
    Task<(IReadOnlyList<ClassRow> Items, int TotalCount)> ListClassesAsync(
        ClassScopeFilter scope, Guid? editionId, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<SubjectRow> Items, int TotalCount)> ListSubjectsAsync(SubjectListCriteria criteria, CancellationToken cancellationToken = default);

    Task<SubjectRow?> GetSubjectAsync(Guid subjectId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The non-deleted path from the subject down to (and including) the item; <c>null</c> when any part is missing
    /// or deleted. Translations are read through their items only (never on their own, L1.1a).
    /// </summary>
    Task<IReadOnlyList<ChainItem>?> GetChainAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<NodeRow> Items, int TotalCount)> ListChildrenAsync(NodeListCriteria criteria, CancellationToken cancellationToken = default);

    Task<NodeRow?> GetNodeRowAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default);
}

/// <summary>One item of a path; the class, edition and its primary language come from the subject (the first item).</summary>
public sealed record ChainItem(
    AcademicNodeKind Kind, Guid Id, Guid ClassId, Guid EditionId, string EditionPrimaryLanguage, NodeStatus Status, IReadOnlyList<TranslationRow> Translations);

public sealed record NodeListCriteria(AcademicNodeKind ChildKind, Guid ParentId, NodeStatus? Status, string? MissingLanguage, int Page, int PageSize);

/// <summary>A chapter, topic or subtopic as read for the admin API (non-deleted only).</summary>
public sealed record NodeRow(
    Guid Id,
    AcademicNodeKind Kind,
    Guid ParentId,
    int DisplayOrder,
    NodeStatus Status,
    IReadOnlyList<TranslationRow> Translations,
    int ChildCount,
    uint Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? FirstPublishedAt);

/// <summary>The class, edition and parent of a chapter, topic or subtopic.</summary>
public sealed record NodeLocation(Guid ClassId, Guid EditionId, AcademicNodeKind ParentKind, Guid ParentId);

/// <summary>Every class, or only these.</summary>
public sealed record ClassScopeFilter(bool AllClasses, IReadOnlyCollection<Guid> ClassIds);

public sealed record SubjectListCriteria(
    Guid ClassId,
    Guid? EditionId,
    NodeStatus? Status,
    SubjectGroup? Group,
    string? MissingLanguage,
    int Page,
    int PageSize);

public sealed record ClassRow(Guid Id, short Grade, int Draft, int Published, int Archived);

public sealed record TranslationRow(string LanguageCode, string Name, string? Description, uint Version);

/// <summary>A subject as read for the admin API (non-deleted only).</summary>
public sealed record SubjectRow(
    Guid Id,
    Guid ClassId,
    Guid EditionId,
    string EditionPrimaryLanguage,
    string Code,
    int DisplayOrder,
    NodeStatus Status,
    IReadOnlyList<SubjectGroup> Groups,
    IReadOnlyList<TranslationRow> Translations,
    int ChildCount,
    uint Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? FirstPublishedAt);
