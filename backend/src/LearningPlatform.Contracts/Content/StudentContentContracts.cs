namespace LearningPlatform.Contracts.Content;

// C.2 Student content (/api/v1/me/content/...): the published learning content of the signed-in Student's approved
// classes. Enum-like values are strings: anchorKind Class | Subject | Chapter | Topic | Subtopic; access Preview |
// Subscribed | Locked; kind (L2.1) Note | Overview | LearningObjectives | Explanation | Definition | Formula | FormulaSheet |
// Example | Application | CommonMistakes | StepByStep. A Student never sees drafts, history, review data or authors. Files
// (L2.1) are listed and served only with Subscribed access, and only those of the published version (OB-7: a preview
// opens the text, never the files). contentType TextNote | Video (L3.2b-1): a video lesson's text is its title and
// description, its kind is always Note (it has none), and it is never a Preview (OB-7 (b)): it opens, and plays, only
// with Subscribed access.

/// <summary>The published items of one anchor of an approved class, in the authors' order (L2.1), then by creation.</summary>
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
/// (covered by an active subscription, readable) or <c>Locked</c> (a subscription is required; only the title and the
/// kind are sent).
/// </summary>
public sealed record StudentContentItemResponse(
    Guid Id,
    string ContentType,
    string AnchorKind,
    Guid AnchorId,
    string Access,
    StudentContentTitleResponse Text,
    string Kind);

/// <summary>L2.1: one file of a lesson's published version (metadata only; the bytes come from the file's own URL).</summary>
public sealed record StudentContentFileResponse(Guid Id, string Type, string FileName, long SizeBytes);

/// <summary>
/// The published text of a readable item (a preview or covered by a subscription) in the language shown. <c>Files</c>
/// (L2.1): the published version's files with <c>Subscribed</c> access; always empty for a <c>Preview</c> (OB-7).
/// </summary>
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
    DateTimeOffset? PublishedAt,
    string Kind,
    IReadOnlyList<StudentContentFileResponse> Files);

/// <summary>
/// L3.2b-1: a short-lived address to watch a video lesson, for a Student with <c>Subscribed</c> access. <c>Provider</c>
/// names the video provider (<c>Fake</c> in development and tests, whose address plays nothing); the address is a
/// credential, opened by the browser in a new tab and never stored, logged or audited. <c>ExpiresAt</c> is when it stops
/// working (UTC).
/// </summary>
public sealed record StudentVideoPlaybackResponse(string Provider, string Url, DateTimeOffset ExpiresAt);
