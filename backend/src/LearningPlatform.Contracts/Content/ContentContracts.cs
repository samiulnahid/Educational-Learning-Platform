using System.Text.Json.Serialization;

namespace LearningPlatform.Contracts.Content;

// C0 content governance, admin API (/api/v1/content/...). No Student endpoint exists in C0. Enum-like values are
// strings: anchorKind Class | Subject | Chapter | Topic | Subtopic; contentType TextNote | McqQuestion (L4) | CqQuestion (L6.2); status Active | Archived;
// state Draft | Submitted | Retracted | RevisionRequested | Published | Superseded | Withdrawn | Archived; decision kind
// Approved | RevisionRequested | Restored; withdrawal category FactualError | Inappropriate | Copyright | Other.
// Versions (concurrency tokens) are opaque strings. L2.1 lesson kind (TextNote versions only): Note | Overview |
// LearningObjectives | Explanation | Definition | Formula | FormulaSheet | Example | Application | CommonMistakes | StepByStep.
// Request bodies accept exactly their declared fields: an unknown JSON field (for example an item, version or author id,
// which come only from the route and the session) makes the body unreadable, i.e. 400 validation.failed.

// ---- Requests ----

/// <summary>One TextNote translation: a title and a Markdown body in one enabled content language.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TextNoteTranslationInput(string LanguageCode, string Title, string Body);

/// <summary>
/// A new TextNote item with its first Draft version (version 1), anchored to an L1 node. <c>Kind</c> (L2.1): the
/// lesson kind; <c>Note</c> when omitted.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateTextNoteRequest(string AnchorKind, Guid AnchorId, IReadOnlyList<TextNoteTranslationInput> Translations, string? Kind = null);

/// <summary>
/// Replaces the translations of a Draft (every language not listed is removed). <c>Version</c> is the version's.
/// <c>Kind</c> (L2.1): the Draft's new lesson kind; unchanged when omitted.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveTextNoteDraftRequest(string Version, IReadOnlyList<TextNoteTranslationInput> Translations, string? Kind = null);

/// <summary>
/// L3.1: a Video item with its first Draft version, on a Topic or Subtopic only (owner decision D2). Each translation
/// carries the title and a description (<c>Body</c>). The video itself is uploaded to the Draft afterwards.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateVideoRequest(string AnchorKind, Guid AnchorId, IReadOnlyList<TextNoteTranslationInput> Translations);

/// <summary>L3.1: replaces the title and description translations of a video Draft. <c>Version</c> is the version's.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveVideoDraftRequest(string Version, IReadOnlyList<TextNoteTranslationInput> Translations);

/// <summary>
/// L2.1: the new order of an anchor's lessons: every lesson the caller sees in <c>GET …/lessons</c>, each exactly once,
/// first to last. <c>Version</c> is the order token of that list.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReorderContentLessonsRequest(IReadOnlyList<Guid> ItemIds, string Version);

/// <summary>A new Draft version copied from an existing version of the same item. <c>Version</c> is the item's.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateContentVersionRequest(Guid SourceVersionId, string Version);

/// <summary>A lifecycle action on one version (submit, retract, approve and publish, archive). <c>Version</c> is the version's.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ContentVersionActionRequest(string Version);

/// <summary>Request a revision of a Submitted version, with the reviewer's comment.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RequestContentRevisionRequest(string Version, string Comment);

/// <summary>Withdraw the Published version, with a category and a non-empty reason.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WithdrawContentRequest(string Version, string Category, string Reason);

/// <summary>Restore an earlier approved (Superseded) version while nothing is published, with a reason.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RestoreContentRequest(string Version, string Reason);

/// <summary>Archive the item (nothing Draft, Submitted or Published remains). <c>Version</c> is the item's.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ArchiveContentItemRequest(string Version);

/// <summary>
/// C.2: sets (<c>true</c>) or clears (<c>false</c>) the item's free-preview designation. <c>Version</c> is the item's.
/// Setting it needs a Published version on a publishable anchor.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetContentPreviewRequest([property: JsonRequired] bool Preview, string Version);

/// <summary>
/// The items of one anchor, newest first; optionally of one content type only (<c>TextNote</c>, <c>McqQuestion</c> or
/// <c>CqQuestion</c>), or (L2.1) only lessons of one kind (their shown version's kind).
/// </summary>
public sealed record ContentItemListRequest
{
    public string? AnchorKind { get; set; }

    public string? ContentType { get; set; }

    public string? Kind { get; set; }

    public Guid? AnchorId { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

// ---- Responses ----

/// <summary>
/// An item in a list: its anchor, status and the title shown for it (its published or latest visible version).
/// L2.1: <c>Kind</c> is that version's lesson kind (<c>null</c> for a question); <c>SortOrder</c> its position among the
/// anchor's items.
/// </summary>
public sealed record ContentItemSummaryResponse(
    Guid Id,
    string ContentType,
    string AnchorKind,
    Guid AnchorId,
    Guid ClassId,
    string Status,
    Guid? PublishedVersionId,
    bool IsPreview,
    string? Title,
    string? TitleLanguage,
    DateTimeOffset CreatedAt,
    string Version,
    string? Kind = null,
    int SortOrder = 0);

/// <summary>One item with the versions and decisions the caller may see (read-access rules, C0 §6).</summary>
public sealed record ContentItemDetailResponse(
    ContentItemSummaryResponse Item,
    IReadOnlyList<ContentVersionResponse> Versions);

/// <summary>
/// A version with its languages, review history and file metadata (OB-61; never bytes, paths or storage keys).
/// <c>Translations</c> (title and body) is filled for the item's open (Draft or Submitted) and Published versions in an
/// item response, and always by <c>GET …/versions/{versionId}</c>; otherwise it is <c>null</c> (load it on demand).
/// <c>Languages</c> is always filled.
/// </summary>
public sealed record ContentVersionResponse(
    Guid Id,
    int Number,
    string State,
    Guid AuthorId,
    Guid? SourceVersionId,
    string? RequiredLanguageCode,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset? RetractedAt,
    DateTimeOffset? PublishedAt,
    DateTimeOffset? SupersededAt,
    DateTimeOffset? WithdrawnAt,
    Guid? WithdrawnBy,
    string? WithdrawalCategory,
    string? WithdrawalReason,
    DateTimeOffset? ArchivedAt,
    IReadOnlyList<string> Languages,
    IReadOnlyList<TextNoteTranslationResponse>? Translations,
    IReadOnlyList<ContentDecisionResponse> Decisions,
    string Version,
    IReadOnlyList<ContentAssetResponse> Assets,
    McqQuestionResponse? Question = null,
    CqQuestionResponse? CqQuestion = null,
    string? Kind = null,
    ContentVideoResponse? Video = null);

/// <summary>
/// L3.1: the video of a version, for staff only: its processing status (<c>Reserved</c>, <c>AwaitingUpload</c>,
/// <c>Processing</c>, <c>Ready</c>, <c>Failed</c>), why it failed, the limits it was reserved with, and the size and
/// duration once known. Never the provider's id or any address.
/// </summary>
public sealed record ContentVideoResponse(
    Guid Id,
    string Status,
    string? FailureCode,
    long MaxBytes,
    int MaxDurationSeconds,
    long? SizeBytes,
    int? DurationSeconds,
    DateTimeOffset? UploadExpiresAt,
    DateTimeOffset StatusChangedAt,
    DateTimeOffset? ReadyAt);

/// <summary>
/// L3.2a: asks for an upload address for a new video of the caller's own Draft. <c>Version</c> is the Draft's token;
/// <c>SizeBytes</c> is the exact size of the file to upload (the resumable upload is created for that length), at
/// most the platform's limit.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReserveVideoUploadRequest(string Version, long SizeBytes);

/// <summary>
/// L3.1, L3.2a: a one-time resumable upload address for the Draft's new video, already created for the requested size
/// (tus 1.0.0: <c>HEAD</c> for the offset, then <c>PATCH</c> with <c>application/offset+octet-stream</c>), valid until
/// <c>UploadExpiresAt</c>. The address is a credential: it is shown once and never stored. A relative address belongs to
/// this API (the development fake provider) and needs the session and the anti-forgery token; an absolute <c>https</c>
/// address is the video provider's and must be sent no cookie and no anti-forgery token.
/// </summary>
public sealed record ContentVideoUploadResponse(ContentVideoResponse Video, string UploadUrl, DateTimeOffset UploadExpiresAt);

/// <summary>
/// L3.1: a short-lived staff preview address of a ready video. <c>Provider</c> is <c>Fake</c> in development and tests
/// (nothing to embed); <c>CloudflareStream</c> is a signed, short-lived player address the admin interface opens in a
/// new tab. The address is a credential: never stored or logged. Never for Students.
/// </summary>
public sealed record ContentVideoPreviewResponse(string Provider, string Url, DateTimeOffset ExpiresAt);

/// <summary>
/// L2.1: the lessons (Active TextNote items) of one anchor that the caller may see, first to last, and the order token
/// a reorder must send back.
/// </summary>
public sealed record ContentLessonOrderResponse(
    string AnchorKind,
    Guid AnchorId,
    IReadOnlyList<ContentItemSummaryResponse> Items,
    string Version);

public sealed record TextNoteTranslationResponse(string LanguageCode, string Title, string Body);

public sealed record ContentDecisionResponse(Guid Id, string Kind, Guid ActorId, string? Text, DateTimeOffset CreatedAt);
