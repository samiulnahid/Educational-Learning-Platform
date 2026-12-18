namespace LearningPlatform.Domain.Content;

// C0 content governance (content-governance.md, owner decisions OB-36–OB-40 and C1–C5, 2026-11-28). These types are the
// mapped rows of the content schema, read without tracking. Every write is an explicit, ordered statement in
// Infrastructure (the version-state and pointer changes must run in a fixed order inside one transaction), and the
// database enforces the invariants with constraints and triggers; see ContentItemRepository and the migration.

/// <summary>A content item: what it is about (its L1 anchor and class) and which version Students would see.</summary>
public sealed class ContentItem
{
    private ContentItem()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>The class of the anchor (the anchor itself for a Class anchor). Never changes.</summary>
    public Guid ClassId { get; private set; }

    public ContentAnchorKind AnchorKind { get; private set; }

    public Guid? SubjectId { get; private set; }

    public Guid? ChapterId { get; private set; }

    public Guid? TopicId { get; private set; }

    public Guid? SubtopicId { get; private set; }

    public ContentType ContentType { get; private set; }

    public ContentItemStatus Status { get; private set; }

    /// <summary>The current Published version (the source of truth, G4), or <c>null</c>.</summary>
    public Guid? PublishedVersionId { get; private set; }

    /// <summary>
    /// C.2: a free preview. Students with approved class access may read the item's current published text without a
    /// subscription; never its files, and never any other item. Effective only while the item is published and visible.
    /// </summary>
    public bool IsPreview { get; private set; }

    /// <summary>
    /// L2.1: the item's position among the items of its anchor (ascending; ties by creation). Set by the database on
    /// insert (after the anchor's last item) and changed only by an audited reorder (owner decision B).
    /// </summary>
    public int SortOrder { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? ArchivedBy { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    /// <summary>Optimistic concurrency token: PostgreSQL's <c>xmin</c>.</summary>
    public uint Version { get; private set; }

    /// <summary>The id of the anchor node (the class id for a Class anchor).</summary>
    public Guid AnchorId => AnchorKind switch
    {
        ContentAnchorKind.Class => ClassId,
        ContentAnchorKind.Subject => SubjectId!.Value,
        ContentAnchorKind.Chapter => ChapterId!.Value,
        ContentAnchorKind.Topic => TopicId!.Value,
        _ => SubtopicId!.Value,
    };
}

/// <summary>One version of an item. Its author never changes; it is never edited once submitted, never deleted.</summary>
public sealed class ContentVersion
{
    private ContentVersion()
    {
    }

    public Guid Id { get; private set; }

    public Guid ItemId { get; private set; }

    public int Number { get; private set; }

    public ContentVersionState State { get; private set; }

    public Guid AuthorId { get; private set; }

    public Guid? SourceVersionId { get; private set; }

    /// <summary>
    /// L2.1: the kind of a TextNote version (always set for a TextNote, never for a question). Changes only while
    /// the version is a Draft; a new version starts with its source's kind (the database enforces all three).
    /// </summary>
    public TextNoteKind? Kind { get; private set; }

    /// <summary>The platform default language required when the version was submitted (C1 snapshot).</summary>
    public string? RequiredLanguageCode { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? SubmittedAt { get; private set; }

    public DateTimeOffset? RetractedAt { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public DateTimeOffset? SupersededAt { get; private set; }

    public Guid? WithdrawnBy { get; private set; }

    public DateTimeOffset? WithdrawnAt { get; private set; }

    public WithdrawalReasonCategory? WithdrawalReasonCategory { get; private set; }

    public string? WithdrawalReason { get; private set; }

    public Guid? ArchivedBy { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    /// <summary>The Approved decision (write-once).</summary>
    public Guid? ApprovalDecisionId { get; private set; }

    /// <summary>The RevisionRequested decision (write-once).</summary>
    public Guid? RevisionDecisionId { get; private set; }

    /// <summary>The latest Restored decision (changes only on a restore; earlier ones stay in the decisions).</summary>
    public Guid? RestoreDecisionId { get; private set; }

    /// <summary>Optimistic concurrency token: PostgreSQL's <c>xmin</c>.</summary>
    public uint Version { get; private set; }
}

/// <summary>The title and Markdown body of a TextNote version in one content language.</summary>
public sealed class TextNoteTranslation
{
    private TextNoteTranslation()
    {
    }

    public Guid VersionId { get; private set; }

    public string LanguageCode { get; private set; } = null!;

    public string Title { get; private set; } = null!;

    public string Body { get; private set; } = null!;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? UpdatedAt { get; private set; }
}

/// <summary>An append-only review decision. Its actor is never the version's author (I-11), SuperAdmin included.</summary>
public sealed class ContentVersionDecision
{
    private ContentVersionDecision()
    {
    }

    public Guid Id { get; private set; }

    public Guid VersionId { get; private set; }

    /// <summary>The version's author, copied through a composite foreign key so it cannot differ.</summary>
    public Guid AuthorId { get; private set; }

    public Guid ActorId { get; private set; }

    public ContentDecisionKind Kind { get; private set; }

    public string? Text { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
