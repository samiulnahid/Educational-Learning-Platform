using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content;

/// <summary>
/// Writes of the content module (Decision I3; C0). Implemented in Infrastructure with explicit, ordered SQL statements:
/// the version-state and pointer changes must run in a fixed order inside the caller's transaction (no batching), and
/// the database checks the invariants (immediately, or at commit for the deferred ones). Rules for callers:
/// <list type="bullet">
/// <item>Every method except <see cref="LocateItemAsync"/> runs inside <c>ITransactionRunner</c>.</item>
/// <item>Lock order: the academic class lock (<c>IAcademicAnchors.LockClassAsync</c>) first, then
/// <see cref="LockItemAsync"/>, for every content write (G8).</item>
/// <item>Nothing here checks permissions, scope or the workflow rules; the handlers do, and the database again.</item>
/// </list>
/// </summary>
public interface IContentItemRepository
{
    /// <summary>The class of an item, without a lock; <c>null</c> when it does not exist.</summary>
    Task<Guid?> LocateItemAsync(Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Locks the item row (<c>SELECT … FOR UPDATE</c>) and returns it with its versions and each version's languages,
    /// never their texts (bounded by the number of versions, not their size); <c>null</c> when it does not exist.
    /// </summary>
    Task<LockedContentItem?> LockItemAsync(Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>The translations of one version of the locked item (ordered by language), e.g. a new version's source.</summary>
    Task<IReadOnlyList<TextNoteContent>> GetTranslationsAsync(Guid versionId, CancellationToken cancellationToken = default);

    Task InsertItemAsync(NewContentItem item, CancellationToken cancellationToken = default);

    Task InsertVersionAsync(NewContentVersion version, CancellationToken cancellationToken = default);

    /// <summary>Replaces every translation of a Draft version (the languages not given are removed).</summary>
    Task ReplaceTranslationsAsync(Guid versionId, IReadOnlyList<TextNoteContent> translations, DateTimeOffset at, CancellationToken cancellationToken = default);

    Task InsertDecisionAsync(NewContentDecision decision, CancellationToken cancellationToken = default);

    Task SubmitAsync(Guid versionId, string requiredLanguageCode, DateTimeOffset at, CancellationToken cancellationToken = default);

    Task RetractAsync(Guid versionId, DateTimeOffset at, CancellationToken cancellationToken = default);

    Task RequestRevisionAsync(Guid versionId, Guid decisionId, CancellationToken cancellationToken = default);

    /// <summary>In this order: the current Published version (if any) becomes Superseded, the version becomes Published, the pointer moves.</summary>
    Task PublishAsync(Guid itemId, Guid versionId, Guid? currentPublishedVersionId, Guid decisionId, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>The Published version becomes Withdrawn and the pointer is cleared.</summary>
    Task WithdrawAsync(Guid itemId, Guid versionId, Guid by, WithdrawalReasonCategory category, string reason, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>A Superseded version becomes Published again (with its restore decision) and the pointer moves to it.</summary>
    Task RestoreAsync(Guid itemId, Guid versionId, Guid decisionId, DateTimeOffset at, CancellationToken cancellationToken = default);

    Task ArchiveVersionAsync(Guid versionId, Guid by, DateTimeOffset at, CancellationToken cancellationToken = default);

    Task ArchiveItemAsync(Guid itemId, Guid by, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>C.2: sets or clears the free-preview designation of an Active item.</summary>
    Task SetPreviewAsync(Guid itemId, bool preview, CancellationToken cancellationToken = default);

    /// <summary>L2.1: changes the lesson kind of a Draft TextNote version.</summary>
    Task SetDraftKindAsync(Guid versionId, TextNoteKind kind, CancellationToken cancellationToken = default);

    /// <summary>
    /// L2.1: locks (<c>SELECT … FOR UPDATE</c>, in id order, after the class lock) the Active TextNote items anchored
    /// exactly to one anchor and returns them in their current order, each with the read-rule fields of its versions.
    /// </summary>
    Task<IReadOnlyList<LockedOrderItem>> LockLessonsAsync(ContentAnchorKind anchorKind, Guid anchorId, CancellationToken cancellationToken = default);

    /// <summary>L2.1: sets the position of one Active item (inside the reorder transaction, after <see cref="LockLessonsAsync"/>).</summary>
    Task SetSortOrderAsync(Guid itemId, int sortOrder, CancellationToken cancellationToken = default);
}

/// <summary>Reads of the content module for the admin API (no tracking, projected).</summary>
public interface IContentReadQueries
{
    /// <summary>
    /// The items of one anchor that have at least one version <paramref name="viewer"/> may see (the read rules of
    /// <see cref="ContentWorkflowPolicy.CanSee"/>, applied in SQL), newest first, paged in SQL, each with those visible
    /// versions only (newest first). The count is exact for the same rules.
    /// </summary>
    /// <remarks>
    /// With <paramref name="kind"/> (L2.1), only TextNote items whose shown version (the published one, else the newest
    /// version the viewer may see) has that lesson kind.
    /// </remarks>
    Task<(IReadOnlyList<ContentItemListRow> Items, int TotalCount)> ListItemsAsync(
        ContentAnchorKind anchorKind, Guid anchorId, ContentType? contentType, TextNoteKind? kind, ContentViewer viewer, int page, int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// One item with all its versions, every version's languages and titles (never bodies) and decisions; <c>null</c>
    /// when it does not exist. A fixed number of queries, whatever the number of versions.
    /// </summary>
    Task<ContentItemDetailRow?> GetItemAsync(Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>The full translations (title and body) of the given versions, in one query.</summary>
    Task<IReadOnlyList<ContentVersionText>> GetTranslationsAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// One version of one item with its full translations and decisions; <c>null</c> when the item has no such version
    /// (a version of another item is answered as missing). A fixed number of queries.
    /// </summary>
    Task<ContentVersionDetailRow?> GetVersionAsync(Guid itemId, Guid versionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// I-12: the current published version of an item, only when the item is Active, its pointer names a Published
    /// version and its whole anchor chain is visible now (an L1 node and every ancestor Published, edition Active), so
    /// a later L1 unpublish hides it. <c>null</c> otherwise. The Student read (C.2) uses it; the caller checks class
    /// access and entitlement. Only TextNote and (L3.2b-1) Video items: a question (L4) is never read on its own by a
    /// Student. A video's translations are its title and description.
    /// </summary>
    Task<PublishedTextNote?> GetVisiblePublishedAsync(Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// C.2: the Active TextNote and (L3.2b-1) Video items (never questions, L4) anchored exactly to one anchor that have a Published version, in
    /// their order (L2.1: the authors' order, then creation), paged in SQL,
    /// each with its published version's titles (never bodies, never any other version). The caller has already
    /// checked that the anchor is visible (published chain) and in the Student's approved classes. A fixed number of
    /// queries.
    /// </summary>
    Task<(IReadOnlyList<PublishedContentRow> Items, int TotalCount)> ListPublishedAsync(
        ContentAnchorKind anchorKind, Guid anchorId, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// L2.1: the Active TextNote items anchored exactly to one anchor that have at least one version
    /// <paramref name="viewer"/> may see, in their order, each with those visible versions (newest first, titles and
    /// kinds, never bodies). Unpaged: an anchor's lessons are ordered as one list. A fixed number of queries.
    /// </summary>
    Task<IReadOnlyList<ContentItemListRow>> ListLessonsAsync(
        ContentAnchorKind anchorKind, Guid anchorId, ContentViewer viewer, CancellationToken cancellationToken = default);
}

/// <summary>A TextNote title and Markdown body in one language (normalized).</summary>
public sealed record TextNoteContent(string LanguageCode, string Title, string Body);

public sealed record NewContentItem(
    Guid Id, Guid ClassId, ContentAnchorKind AnchorKind, Guid AnchorId, ContentType ContentType, Guid CreatedBy, DateTimeOffset CreatedAt);

/// <summary>A new Draft version. <c>Kind</c> (L2.1): a TextNote's lesson kind (the source's for a copy); <c>null</c> for a question.</summary>
public sealed record NewContentVersion(Guid Id, Guid ItemId, int Number, Guid AuthorId, Guid? SourceVersionId, DateTimeOffset CreatedAt, TextNoteKind? Kind = null);

public sealed record NewContentDecision(
    Guid Id, Guid VersionId, Guid AuthorId, Guid ActorId, ContentDecisionKind Kind, string? Text, DateTimeOffset CreatedAt);

/// <summary>The locked item with its versions (their languages, not their texts), read inside the write transaction.</summary>
public sealed record LockedContentItem(ContentItemRow Item, IReadOnlyList<ContentVersionRow> Versions);

public sealed record ContentItemRow(
    Guid Id, Guid ClassId, ContentAnchorKind AnchorKind, Guid AnchorId, ContentType ContentType, ContentItemStatus Status,
    Guid? PublishedVersionId, uint Version, bool IsPreview);

public sealed record ContentVersionRow(
    Guid Id, int Number, ContentVersionState State, Guid AuthorId, string? RequiredLanguageCode, DateTimeOffset? SubmittedAt,
    DateTimeOffset? RetractedAt, uint Version, IReadOnlyList<string> LanguageCodes, TextNoteKind? Kind = null);

/// <summary>L2.1: a locked lesson of an anchor: its position and the read-rule fields of its versions.</summary>
public sealed record LockedOrderItem(Guid ItemId, int SortOrder, DateTimeOffset CreatedAt, IReadOnlyList<ContentVersionVisibility> Versions);

/// <summary>The fields of the C0 read rule of one version (<see cref="ContentWorkflowPolicy.CanSee"/>).</summary>
public sealed record ContentVersionVisibility(ContentVersionState State, Guid AuthorId, bool WasSubmitted);

public sealed record ContentItemListRow(ContentItem Item, IReadOnlyList<ContentVersionListRow> Versions);

/// <summary>A version as a list needs it: enough to apply the read rules and pick a title.</summary>
public sealed record ContentVersionListRow(
    Guid Id, int Number, ContentVersionState State, Guid AuthorId, bool WasSubmitted, IReadOnlyList<TextNoteContent> Translations, TextNoteKind? Kind = null);

public sealed record ContentItemDetailRow(
    ContentItem Item, IReadOnlyList<ContentVersion> Versions, IReadOnlyList<ContentVersionTitle> Titles, IReadOnlyList<ContentVersionDecision> Decisions);

/// <summary>One translation's language and title (no body): enough for a version's languages and the item's title.</summary>
public sealed record ContentVersionTitle(Guid VersionId, string LanguageCode, string Title);

/// <summary>One full translation of a version.</summary>
public sealed record ContentVersionText(Guid VersionId, TextNoteContent Text);

public sealed record ContentVersionDetailRow(
    ContentVersion Version, IReadOnlyList<TextNoteContent> Translations, IReadOnlyList<ContentVersionDecision> Decisions);

/// <summary>The current published version of a visible item with its full text, where the item is and whether it is a preview.</summary>
public sealed record PublishedTextNote(
    Guid ItemId,
    Guid VersionId,
    IReadOnlyList<TextNoteContent> Translations,
    Guid ClassId,
    ContentAnchorKind AnchorKind,
    Guid AnchorId,
    ContentType ContentType,
    bool IsPreview,
    DateTimeOffset? PublishedAt,
    TextNoteKind Kind = TextNoteKind.Note);

/// <summary>A published item for a Student list: where it is, whether it is a preview, its published version's titles.</summary>
public sealed record PublishedContentRow(
    Guid ItemId, Guid ClassId, ContentAnchorKind AnchorKind, Guid AnchorId, ContentType ContentType, bool IsPreview, Guid VersionId,
    IReadOnlyList<ContentVersionTitle> Titles, TextNoteKind Kind = TextNoteKind.Note);
