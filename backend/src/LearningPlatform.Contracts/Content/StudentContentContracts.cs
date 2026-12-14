namespace LearningPlatform.Contracts.Content;

// C.2 Student content (/api/v1/me/content/...): the published learning content of the signed-in Student's approved
// classes. Enum-like values are strings: anchorKind Class | Subject | Chapter | Topic | Subtopic; access Preview |
// Subscribed | Locked. A Student never sees drafts, history, review data or authors, and never a file.

/// <summary>The published items of one anchor of an approved class, in their creation order.</summary>
public sealed record StudentContentListRequest
{
    public string? AnchorKind { get; set; }

    public Guid? AnchorId { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

/// <summary>
/// The title of a published item (or its text) in the language shown: the interface language, else the platform
/// default, else the first available. <c>IsFallback</c> is true when it is not the interface language.
/// </summary>
public sealed record StudentContentTitleResponse(string Title, string Language, bool IsFallback);

/// <summary>
/// One published item in a Student list. <c>Access</c>: <c>Preview</c> (a free preview, readable), <c>Subscribed</c>
/// (covered by an active subscription, readable) or <c>Locked</c> (a subscription is required; only the title is sent).
/// </summary>
public sealed record StudentContentItemResponse(
    Guid Id,
    string ContentType,
    string AnchorKind,
    Guid AnchorId,
    string Access,
    StudentContentTitleResponse Text);

/// <summary>The published text of a readable item (a preview or covered by a subscription) in the language shown.</summary>
public sealed record StudentContentItemDetailResponse(
    Guid Id,
    string ContentType,
    string AnchorKind,
    Guid AnchorId,
    Guid ClassId,
    string Access,
    string Title,
    string Body,
    string Language,
    bool IsFallback,
    DateTimeOffset? PublishedAt);
