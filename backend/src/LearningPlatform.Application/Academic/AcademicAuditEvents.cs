namespace LearningPlatform.Application.Academic;

/// <summary>
/// The academic audit actions and entity types (L1-B §8). Every write records one event in the same transaction as the
/// change; reads and requests that change nothing record none. Values never contain personal data beyond the actor
/// (added by the audit log). Keys avoid the redactor's secret words: the subject code is <c>subjectCode</c>.
/// </summary>
public static class AcademicAuditEvents
{
    public const string NodeCreated = "academic.node_created";
    public const string NodeUpdated = "academic.node_updated";
    public const string TranslationSaved = "academic.translation_saved";
    public const string TranslationRemoved = "academic.translation_removed";
    public const string NodePublished = "academic.node_published";
    public const string NodeUnpublished = "academic.node_unpublished";
    public const string NodeArchived = "academic.node_archived";
    public const string NodeRestored = "academic.node_restored";
    public const string NodeDeleted = "academic.node_deleted";
    public const string ChildrenReordered = "academic.children_reordered";

    public static IReadOnlyList<string> All { get; } =
    [
        NodeCreated, NodeUpdated, TranslationSaved, TranslationRemoved, NodePublished, NodeUnpublished, NodeArchived,
        NodeRestored, NodeDeleted, ChildrenReordered,
    ];

    public const string EntitySubject = "subject";
    public const string EntityChapter = "chapter";
    public const string EntityTopic = "topic";
    public const string EntitySubtopic = "subtopic";

    /// <summary>The parent of a subject reorder.</summary>
    public const string EntityClass = "class";
}
