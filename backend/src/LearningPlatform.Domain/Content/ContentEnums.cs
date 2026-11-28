namespace LearningPlatform.Domain.Content;

/// <summary>The L1 level a content item is anchored to (C0, owner decision C3). Stored as text.</summary>
public enum ContentAnchorKind
{
    Class,
    Subject,
    Chapter,
    Topic,
    Subtopic,
}

/// <summary>The content types. C0 implements only <see cref="TextNote"/> (title and Markdown body). Stored as text.</summary>
public enum ContentType
{
    TextNote,
}

/// <summary>An item is Active until it is archived; archiving is final (C5). Stored as text.</summary>
public enum ContentItemStatus
{
    Active,
    Archived,
}

/// <summary>
/// The state of one content version (content-governance.md §1, C0 design). Stored as text. A version is never deleted
/// (OB-39). <see cref="Retracted"/>, <see cref="RevisionRequested"/>, <see cref="Withdrawn"/> and <see cref="Archived"/>
/// are final for the version: further changes are a new version (G7, C2).
/// </summary>
public enum ContentVersionState
{
    Draft,
    Submitted,
    Retracted,
    RevisionRequested,
    Published,
    Superseded,
    Withdrawn,
    Archived,
}

/// <summary>A review decision (append-only, <c>content.version_decisions</c>). Stored as text.</summary>
public enum ContentDecisionKind
{
    Approved,
    RevisionRequested,
    Restored,
}

/// <summary>The stable, language-neutral withdrawal reason categories (owner decision 3). Stored as text.</summary>
public enum WithdrawalReasonCategory
{
    FactualError,
    Inappropriate,
    Copyright,
    Other,
}
