using System.Text.Json.Serialization;

namespace LearningPlatform.Contracts.Content;

// C0 content governance, admin API (/api/v1/content/...). No Student endpoint exists in C0. Enum-like values are
// strings: anchorKind Class | Subject | Chapter | Topic | Subtopic; contentType TextNote | McqQuestion (L4) | CqQuestion (L6.2); status Active | Archived;
// state Draft | Submitted | Retracted | RevisionRequested | Published | Superseded | Withdrawn | Archived; decision kind
// Approved | RevisionRequested | Restored; withdrawal category FactualError | Inappropriate | Copyright | Other.
// Versions (concurrency tokens) are opaque strings.
// Request bodies accept exactly their declared fields: an unknown JSON field (for example an item, version or author id,
// which come only from the route and the session) makes the body unreadable, i.e. 400 validation.failed.

// ---- Requests ----

/// <summary>One TextNote translation: a title and a Markdown body in one enabled content language.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TextNoteTranslationInput(string LanguageCode, string Title, string Body);

/// <summary>A new TextNote item with its first Draft version (version 1), anchored to an L1 node.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateTextNoteRequest(string AnchorKind, Guid AnchorId, IReadOnlyList<TextNoteTranslationInput> Translations);

/// <summary>Replaces the translations of a Draft (every language not listed is removed). <c>Version</c> is the version's.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveTextNoteDraftRequest(string Version, IReadOnlyList<TextNoteTranslationInput> Translations);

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

/// <summary>The items of one anchor, newest first; optionally of one content type only (<c>TextNote</c>, <c>McqQuestion</c> or <c>CqQuestion</c>).</summary>
public sealed record ContentItemListRequest
{
    public string? AnchorKind { get; set; }

    public string? ContentType { get; set; }

    public Guid? AnchorId { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

// ---- Responses ----

/// <summary>An item in a list: its anchor, status and the title shown for it (its published or latest visible version).</summary>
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
    string Version);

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
    CqQuestionResponse? CqQuestion = null);

public sealed record TextNoteTranslationResponse(string LanguageCode, string Title, string Body);

public sealed record ContentDecisionResponse(Guid Id, string Kind, Guid ActorId, string? Text, DateTimeOffset CreatedAt);
