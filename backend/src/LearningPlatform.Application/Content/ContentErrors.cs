using LearningPlatform.Application.Common.Results;

namespace LearningPlatform.Application.Content;

/// <summary>The stable error codes of the content module (<c>content.&lt;entity&gt;.&lt;reason&gt;</c>), localized in the API resources.</summary>
public static class ContentErrorCodes
{
    public const string ItemNotFound = "content.item.not_found";
    public const string VersionNotFound = "content.version.not_found";
    public const string AnchorNotFound = "content.anchor.not_found";
    public const string AnchorNotPublished = "content.anchor.not_published";
    public const string AnchorEditionNotActive = "content.anchor.edition_not_active";
    public const string ItemArchived = "content.item.archived";
    public const string OpenVersionExists = "content.item.open_version_exists";
    public const string ItemHasOpenVersion = "content.item.has_open_version";
    public const string ItemHasPublishedVersion = "content.item.has_published_version";
    public const string VersionNotEditable = "content.version.not_editable";
    public const string InvalidTransition = "content.version.invalid_transition";
    public const string VersionConflict = "content.version.version_conflict";
    public const string AuthorOnly = "content.version.author_only";
    public const string SelfReviewForbidden = "content.review.self_review_forbidden";
    public const string RestorePublishedVersionExists = "content.restore.published_version_exists";
    public const string RestoreTargetNotRestorable = "content.restore.target_not_restorable";
    public const string WithdrawalReasonRequired = "content.withdrawal.reason_required";
    public const string TranslationRequiredLanguage = "content.translation.required_language";
    public const string AssetNotFound = "content.asset.not_found";
    public const string AssetInvalidUpload = "content.asset.invalid_upload";
    public const string AssetUnsupportedType = "content.asset.unsupported_type";
    public const string AssetTooLarge = "content.asset.too_large";
    public const string AssetStorageUnavailable = "content.asset.storage_unavailable";
    public const string AssetLimitReached = "content.asset.limit_reached";
    public const string PreviewNotPublished = "content.preview.not_published";
    public const string SubscriptionRequired = "content.subscription_required";
    public const string QuestionIncomplete = "content.question.incomplete";
    public const string CqQuestionIncomplete = "content.cq_question.incomplete";
    public const string PreviewNotSupported = "content.preview.not_supported";
    public const string WrongContentType = "content.item.wrong_content_type";
    public const string OrderConflict = "content.order.conflict";
    public const string OrderItemsMismatch = "content.order.items_mismatch";
    public const string VideoAnchorNotAllowed = "content.video.anchor_not_allowed";
    public const string VideoNotFound = "content.video.not_found";
    public const string VideoNotReady = "content.video.not_ready";
    public const string VideoUploadInProgress = "content.video.upload_in_progress";
    public const string VideoProviderUnavailable = "content.video.provider_unavailable";
    public const string VideoTooLarge = "content.video.too_large";
    public const string VideoUploadOffsetMismatch = "content.video.upload_offset_mismatch";
    public const string VideoInvalidUploadChunk = "content.video.invalid_upload_chunk";
    public const string VideoPlaybackNotReady = "content.video.playback_not_ready";
    public const string Forbidden = "auth.forbidden";
}

/// <summary>The expected failures of the content module; the messages are English fallbacks of the localized texts.</summary>
public static class ContentErrors
{
    public static readonly Error ItemNotFound = Error.NotFound(ContentErrorCodes.ItemNotFound, "The content item was not found.");
    public static readonly Error VersionNotFound = Error.NotFound(ContentErrorCodes.VersionNotFound, "The content version was not found.");
    public static readonly Error AnchorNotFound = Error.NotFound(ContentErrorCodes.AnchorNotFound, "The academic item was not found.");
    public static readonly Error AnchorNotPublished = Error.BusinessRule(ContentErrorCodes.AnchorNotPublished, "The academic item or one of its ancestors is not published.");
    public static readonly Error AnchorEditionNotActive = Error.BusinessRule(ContentErrorCodes.AnchorEditionNotActive, "The curriculum edition of the academic item is not active.");
    public static readonly Error ItemArchived = Error.BusinessRule(ContentErrorCodes.ItemArchived, "The content item is archived.");
    public static readonly Error OpenVersionExists = Error.Conflict(ContentErrorCodes.OpenVersionExists, "The item already has a Draft or Submitted version.");
    public static readonly Error ItemHasOpenVersion = Error.BusinessRule(ContentErrorCodes.ItemHasOpenVersion, "The item still has a Draft or Submitted version.");
    public static readonly Error ItemHasPublishedVersion = Error.BusinessRule(ContentErrorCodes.ItemHasPublishedVersion, "The item has a Published version.");
    public static readonly Error VersionNotEditable = Error.BusinessRule(ContentErrorCodes.VersionNotEditable, "Only a Draft can be changed.");
    public static readonly Error InvalidTransition = Error.BusinessRule(ContentErrorCodes.InvalidTransition, "This action is not possible in the version's current state.");
    public static readonly Error VersionConflict = Error.Conflict(ContentErrorCodes.VersionConflict, "The item was changed by someone else. Reload it and try again.");
    public static readonly Error AuthorOnly = Error.Forbidden(ContentErrorCodes.AuthorOnly, "Only the version's author can do this.");
    public static readonly Error SelfReviewForbidden = Error.BusinessRule(ContentErrorCodes.SelfReviewForbidden, "An author cannot review, approve or restore their own version.");
    public static readonly Error RestorePublishedVersionExists = Error.BusinessRule(ContentErrorCodes.RestorePublishedVersionExists, "The item already has a Published version.");
    public static readonly Error RestoreTargetNotRestorable = Error.BusinessRule(ContentErrorCodes.RestoreTargetNotRestorable, "Only an earlier approved version that was never withdrawn can be restored.");
    public static readonly Error WithdrawalReasonRequired = Error.Validation(ContentErrorCodes.WithdrawalReasonRequired, "A withdrawal needs a category and a reason.");
    public static readonly Error TranslationRequiredLanguage = Error.BusinessRule(ContentErrorCodes.TranslationRequiredLanguage, "The version needs a title and body in the platform default language.");
    public static readonly Error AssetNotFound = Error.NotFound(ContentErrorCodes.AssetNotFound, "The file was not found.");
    public static readonly Error AssetInvalidUpload = Error.Validation(ContentErrorCodes.AssetInvalidUpload, "Send exactly one non-empty file in a multipart form field named \"file\".");
    public static readonly Error AssetUnsupportedType = Error.Validation(ContentErrorCodes.AssetUnsupportedType, "Only PDF, PNG, JPEG and WebP files are accepted, and the file's contents must match its extension.");
    public static readonly Error AssetTooLarge = Error.Validation(ContentErrorCodes.AssetTooLarge, "The file is larger than 25 MB.");
    public static readonly Error AssetLimitReached = Error.BusinessRule(ContentErrorCodes.AssetLimitReached, "A version can hold at most 20 files.");
    public static readonly Error PreviewNotPublished = Error.BusinessRule(ContentErrorCodes.PreviewNotPublished, "Only an item with a published version can be a free preview.");
    /// <summary>OB-7 (a), owner decision 2026-12-14: in-scope content without an entitlement or a preview; nothing of it is sent.</summary>
    public static readonly Error SubscriptionRequired = Error.Forbidden(ContentErrorCodes.SubscriptionRequired, "This lesson needs a subscription.");
    /// <summary>L4: an MCQ version needs a difficulty, 2–8 options with at least one correct, and every option in the default language.</summary>
    public static readonly Error QuestionIncomplete = Error.BusinessRule(ContentErrorCodes.QuestionIncomplete, "The question needs at least two options, at least one correct option, and every option text in the platform default language.");
    /// <summary>L6.2: a CQ version needs 1–10 sub-questions, each with marks and a prompt and a model answer in the default language.</summary>
    public static readonly Error CqQuestionIncomplete = Error.BusinessRule(ContentErrorCodes.CqQuestionIncomplete, "The CQ needs one to ten sub-questions, each with a prompt and a model answer in the platform default language.");
    /// <summary>L4: questions are never previews on their own; free preview of practice goes through a preview quiz.</summary>
    public static readonly Error PreviewNotSupported = Error.BusinessRule(ContentErrorCodes.PreviewNotSupported, "Only lessons can be free previews; designate a quiz instead.");
    public static readonly Error WrongContentType = Error.BusinessRule(ContentErrorCodes.WrongContentType, "This action does not apply to this kind of content.");
    /// <summary>L2.1: the order token is stale (someone else reordered, or a lesson was added, published, withdrawn or archived).</summary>
    public static readonly Error OrderConflict = Error.Conflict(ContentErrorCodes.OrderConflict, "The order of these lessons was changed by someone else. Reload it and try again.");
    /// <summary>L2.1: a reorder must name every lesson of the anchor the caller may see, exactly once, and nothing else.</summary>
    public static readonly Error OrderItemsMismatch = Error.BusinessRule(ContentErrorCodes.OrderItemsMismatch, "The new order must list every lesson of this academic item exactly once, and nothing else.");
    /// <summary>L3.1, owner decision D2: a video belongs to a Topic or a Subtopic only.</summary>
    public static readonly Error VideoAnchorNotAllowed = Error.BusinessRule(ContentErrorCodes.VideoAnchorNotAllowed, "A video can be added only to a topic or a subtopic.");
    /// <summary>L3.1: the version has no video (none was uploaded, or it was removed).</summary>
    public static readonly Error VideoNotFound = Error.NotFound(ContentErrorCodes.VideoNotFound, "This version has no video.");
    /// <summary>L3.1: a video version is submitted, approved and published only with a video that finished processing.</summary>
    public static readonly Error VideoNotReady = Error.BusinessRule(ContentErrorCodes.VideoNotReady, "The version needs a video that has finished processing before it can be submitted, approved or published.");
    /// <summary>L3.1: another upload is being prepared for the same Draft.</summary>
    public static readonly Error VideoUploadInProgress = Error.Conflict(ContentErrorCodes.VideoUploadInProgress, "Another upload is being prepared for this version. Try again in a moment.");
    /// <summary>L3.2a: the declared file size is over the platform's video upload limit (owner decision D3).</summary>
    public static readonly Error VideoTooLarge = Error.Validation(ContentErrorCodes.VideoTooLarge, "The video file is larger than the allowed size.");
    /// <summary>L3.2a, the development fake provider's resumable upload: the client's offset is not the upload's.</summary>
    public static readonly Error VideoUploadOffsetMismatch = Error.Conflict(ContentErrorCodes.VideoUploadOffsetMismatch, "The upload continued from the wrong position. Try the upload again.");
    /// <summary>L3.2a, the development fake provider's resumable upload: a missing tus header, or a chunk against the chunk rules or past the declared length.</summary>
    public static readonly Error VideoInvalidUploadChunk = Error.Validation(ContentErrorCodes.VideoInvalidUploadChunk, "A part of the upload was not valid. Try the upload again.");
    /// <summary>L3.2b-1: a Student's video lesson has no ready video to play (its published version's video is not Ready).</summary>
    public static readonly Error VideoPlaybackNotReady = Error.BusinessRule(ContentErrorCodes.VideoPlaybackNotReady, "This video is not ready to play. Try again later.");
    public static readonly Error VideoProviderUnavailable = Error.Unavailable(ContentErrorCodes.VideoProviderUnavailable, "The video service is not available. Try again later.");
    public static readonly Error AssetStorageUnavailable = Error.Unavailable(ContentErrorCodes.AssetStorageUnavailable, "File storage is not available. Try again later.");
    /// <summary>The shared 403 code; its title is the framework default, so the API localizes it like every other 403.</summary>
    public static readonly Error Forbidden = Error.Forbidden(ContentErrorCodes.Forbidden, "Forbidden");
}

/// <summary>The audit actions and entity types of the content module (one event per action, same transaction).</summary>
public static class ContentAuditEvents
{
    public const string EntityItem = "content_item";
    public const string EntityVersion = "content_version";
    /// <summary>L2.1: the lessons of one academic item (the entity id is the anchor's id).</summary>
    public const string EntityAnchor = "content_anchor";

    public const string ItemCreated = "content.item_created";
    public const string VersionCreated = "content.version_created";
    public const string DraftUpdated = "content.draft_updated";
    public const string VersionSubmitted = "content.version_submitted";
    public const string VersionRetracted = "content.version_retracted";
    public const string RevisionRequested = "content.revision_requested";
    public const string VersionPublished = "content.version_published";
    public const string VersionWithdrawn = "content.version_withdrawn";
    public const string VersionRestored = "content.version_restored";
    public const string VersionArchived = "content.version_archived";
    public const string ItemArchived = "content.item_archived";
    public const string AssetUploaded = "content.asset_uploaded";
    public const string AssetDeleted = "content.asset_deleted";
    public const string ItemPreviewSet = "content.item_preview_set";
    public const string ItemPreviewCleared = "content.item_preview_cleared";
    public const string ItemsReordered = "content.items_reordered";
    /// <summary>L3.1: an upload address was issued and its video linked to the Draft (never the address itself).</summary>
    public const string VideoUploadReserved = "content.video_upload_reserved";
    /// <summary>L3.1: a video's processing status changed (Processing, Ready, Failed).</summary>
    public const string VideoStatusChanged = "content.video_status_changed";
    /// <summary>L3.1: the Draft's video was removed.</summary>
    public const string VideoRemoved = "content.video_removed";
    /// <summary>
    /// L3.2b-1: a Student was given a playback address for a video lesson (metadata only: the Student, the item, the time
    /// and the outcome; never the address, a token or the provider's id).
    /// </summary>
    public const string VideoPlaybackIssued = "content.video_playback_issued";
    /// <summary>
    /// L3.2b-1 security event: a Student's playback requests went over a limit (<c>rule</c>: <c>per_video</c> or
    /// <c>per_student</c>); recorded at most once per Student, rule and limit window.
    /// </summary>
    public const string VideoPlaybackRateLimited = "content.video_playback_rate_limited";
}
