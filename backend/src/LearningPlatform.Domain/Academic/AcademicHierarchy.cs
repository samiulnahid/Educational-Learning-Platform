namespace LearningPlatform.Domain.Academic;

/// <summary>The fixed five-level hierarchy below a class: Subject → Chapter → Topic → Subtopic (L1-B §2).</summary>
public static class AcademicHierarchy
{
    /// <summary>The level above <paramref name="kind"/>; <c>null</c> for a subject (its parent is a class, not an item).</summary>
    public static AcademicNodeKind? ParentOf(AcademicNodeKind kind) => kind switch
    {
        AcademicNodeKind.Subject => null,
        AcademicNodeKind.Chapter => AcademicNodeKind.Subject,
        AcademicNodeKind.Topic => AcademicNodeKind.Chapter,
        AcademicNodeKind.Subtopic => AcademicNodeKind.Topic,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown level."),
    };

    /// <summary>The level below <paramref name="kind"/>; <c>null</c> for a subtopic (the deepest level).</summary>
    public static AcademicNodeKind? ChildOf(AcademicNodeKind kind) => kind switch
    {
        AcademicNodeKind.Subject => AcademicNodeKind.Chapter,
        AcademicNodeKind.Chapter => AcademicNodeKind.Topic,
        AcademicNodeKind.Topic => AcademicNodeKind.Subtopic,
        AcademicNodeKind.Subtopic => null,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown level."),
    };

    /// <summary>A new Draft child of <paramref name="childKind"/> under <paramref name="parentId"/> (chapters and below).</summary>
    public static AcademicNode NewChild(AcademicNodeKind childKind, Guid parentId, int displayOrder) => childKind switch
    {
        AcademicNodeKind.Chapter => new Chapter(parentId, displayOrder),
        AcademicNodeKind.Topic => new Topic(parentId, displayOrder),
        AcademicNodeKind.Subtopic => new Subtopic(parentId, displayOrder),
        _ => throw new ArgumentOutOfRangeException(nameof(childKind), childKind, "Subjects are created with their edition and class."),
    };
}
