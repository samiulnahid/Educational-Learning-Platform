using LearningPlatform.Domain.Common;

namespace LearningPlatform.Domain.Academic;

/// <summary>
/// A subject, chapter, topic or subtopic (L1-B §2, §6): ordering, the Draft → Published → Archived lifecycle and soft
/// deletion. This class enforces only the item's own state machine. Rules that need context (required translations,
/// the parent's state, child limits, references from learning content, permissions) are checked by the use cases
/// before they call these methods.
/// <list type="bullet">
/// <item>Nothing is ever hard-deleted. Only a Draft that was never published can be soft-deleted; the database
/// enforces the same rule (<c>ck_&lt;table&gt;_deleted_never_published</c>).</item>
/// <item>Archived and deleted items are read-only, except that an Archived item keeps its place among its siblings
/// and can be restored to Draft.</item>
/// <item>The parent never changes (moving between parents is deferred).</item>
/// <item>Removing a child row (a translation, a subject group) returns the removed row, and the persistence caller
/// deletes it explicitly (L1.1a), so the deletion does not depend on EF Core's orphan handling and can be audited.
/// The foreign keys stay <c>RESTRICT</c>: they restrict deleting a parent, never a child row. (EF Core also deletes
/// such a removed row on save by itself; L1.1a measured and pinned that, see <c>AcademicSchemaTests</c>.)</item>
/// </list>
/// Not mapped as an EF inheritance hierarchy: each level has its own table.
/// </summary>
public abstract class AcademicNode : AuditableEntity
{
    /// <summary>At most this many (non-deleted) children per parent, so a reorder fits one page (L1-B §6).</summary>
    public const int MaxChildren = 100;

    public const int StatusMaxLength = 20;

    protected AcademicNode()
    {
    }

    protected AcademicNode(int displayOrder)
    {
        DisplayOrder = ValidOrder(displayOrder);
        Status = NodeStatus.Draft;
    }

    public abstract AcademicNodeKind Kind { get; }

    /// <summary>The loaded translations of any level (a method, so EF Core never maps it).</summary>
    public abstract IReadOnlyCollection<AcademicTranslation> GetTranslations();

    /// <summary>Adds or updates a translation of any level (the level's own <c>SetTranslation</c>).</summary>
    public abstract AcademicTranslation SetContentTranslation(string languageCode, string name, string? description);

    /// <summary>Removes and returns a translation of any level (the level's own <c>RemoveTranslation</c>).</summary>
    public abstract AcademicTranslation? RemoveContentTranslation(string languageCode);

    /// <summary>Position among the siblings, from 1. Reads sort by (<c>display_order</c>, <c>id</c>).</summary>
    public int DisplayOrder { get; private set; }

    public NodeStatus Status { get; private set; }

    /// <summary>When the item was most recently published.</summary>
    public DateTimeOffset? PublishedAt { get; private set; }

    /// <summary>When the item was first published; once set, the item can never be deleted (only archived).</summary>
    public DateTimeOffset? FirstPublishedAt { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public Guid? DeletedBy { get; private set; }

    /// <summary>Optimistic concurrency token: PostgreSQL's <c>xmin</c>, never written by the application.</summary>
    public uint Version { get; private set; }

    public bool WasEverPublished => FirstPublishedAt is not null;

    /// <summary>Whether the item's own data (code, groups, translations) may change.</summary>
    public bool IsEditable => !IsDeleted && Status != NodeStatus.Archived;

    public bool CanPublish => !IsDeleted && Status == NodeStatus.Draft;

    public bool CanUnpublish => !IsDeleted && Status == NodeStatus.Published;

    public bool CanArchive => !IsDeleted && Status is NodeStatus.Draft or NodeStatus.Published;

    public bool CanRestore => !IsDeleted && Status == NodeStatus.Archived;

    public bool CanDelete => !IsDeleted && Status == NodeStatus.Draft && !WasEverPublished;

    /// <summary>Moves the item to another position among its siblings (also while Archived).</summary>
    public void MoveTo(int displayOrder)
    {
        EnsureNotDeleted();
        DisplayOrder = ValidOrder(displayOrder);
    }

    public void Publish(DateTimeOffset at)
    {
        EnsureTransition(CanPublish, nameof(Publish));
        Status = NodeStatus.Published;
        PublishedAt = at;
        FirstPublishedAt ??= at;
    }

    public void Unpublish()
    {
        EnsureTransition(CanUnpublish, nameof(Unpublish));
        Status = NodeStatus.Draft;
    }

    public void Archive()
    {
        EnsureTransition(CanArchive, nameof(Archive));
        Status = NodeStatus.Archived;
    }

    public void Restore()
    {
        EnsureTransition(CanRestore, nameof(Restore));
        Status = NodeStatus.Draft;
    }

    /// <summary>Soft delete (never a hard delete). Allowed only for a Draft that was never published.</summary>
    public void MarkDeleted(DateTimeOffset at, Guid? by)
    {
        EnsureTransition(CanDelete, "Delete");
        IsDeleted = true;
        DeletedAt = at;
        DeletedBy = by;
    }

    protected void EnsureEditable()
    {
        if (!IsEditable)
        {
            throw new InvalidOperationException("An archived or deleted academic item cannot be changed.");
        }
    }

    /// <summary>Adds or updates the translation of <paramref name="languageCode"/>; returns it.</summary>
    protected TTranslation SetTranslation<TTranslation>(
        List<TTranslation> translations,
        string languageCode,
        string name,
        string? description,
        Func<TTranslation> create)
        where TTranslation : AcademicTranslation
    {
        EnsureEditable();
        var existing = translations.SingleOrDefault(translation => translation.LanguageCode == languageCode);
        if (existing is not null)
        {
            existing.Update(name, description);
            return existing;
        }

        var created = create();
        translations.Add(created);
        return created;
    }

    /// <summary>
    /// Removes the translation of <paramref name="languageCode"/> from this item and returns it; <c>null</c> when there
    /// is none. The caller's persistence deletes the returned row explicitly (see the class remarks).
    /// </summary>
    protected TTranslation? RemoveTranslation<TTranslation>(List<TTranslation> translations, string languageCode)
        where TTranslation : AcademicTranslation
    {
        EnsureEditable();
        var existing = translations.SingleOrDefault(translation => translation.LanguageCode == languageCode);
        if (existing is null)
        {
            return null;
        }

        translations.Remove(existing);
        return existing;
    }

    private void EnsureNotDeleted()
    {
        if (IsDeleted)
        {
            throw new InvalidOperationException("A deleted academic item cannot be changed.");
        }
    }

    private void EnsureTransition(bool allowed, string operation)
    {
        if (!allowed)
        {
            throw new InvalidOperationException($"{operation} is not allowed for a {Kind} in status {Status}{(IsDeleted ? " (deleted)" : string.Empty)}.");
        }
    }

    private static int ValidOrder(int displayOrder) =>
        displayOrder >= 1 ? displayOrder : throw new ArgumentOutOfRangeException(nameof(displayOrder), displayOrder, "Positions start at 1.");
}
