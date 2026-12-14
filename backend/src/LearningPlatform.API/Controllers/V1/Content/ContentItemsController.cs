using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Content.Items;
using LearningPlatform.Application.Content.Versions;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Content;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Content;

/// <summary>
/// Content governance (C0; content-governance.md): TextNote items anchored to the academic structure, their versions
/// and the review workflow. Admin only (Students read published content through <c>/api/v1/me/content</c>, C.2). Writes require the permission
/// named on each action (<c>content.author</c>, <c>content.review</c>, <c>content.withdraw</c> or <c>content.preview</c>); reads need any one of them
/// (checked in the handler, <c>403 auth.forbidden</c>). Items outside the caller's class scope are answered as not
/// found. Every write takes the current <c>version</c> token (<c>409 content.version.version_conflict</c> when
/// stale), needs a frontend Origin and a CSRF token, and is audited in the same transaction. Reviewer ≠ author is
/// enforced for every role, SuperAdmin included (<c>422 content.review.self_review_forbidden</c>). Nothing is cached
/// and nothing is ever deleted.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/content/items")]
public sealed class ContentItemsController : ApiControllerBase
{
    /// <summary>The items of one anchor (Class, Subject, Chapter, Topic or Subtopic) with at least one version the caller may see.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<ContentItemSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<ContentItemSummaryResponse>>> List(
        [FromQuery] ContentItemListRequest request, [FromServices] ContentItemHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.ListAsync(request, cancellationToken));

    /// <summary>Creates a TextNote item with its first Draft version (the anchor need not be published yet).</summary>
    [HttpPost]
    [RequirePermission(Permissions.ContentAuthor)]
    [ProducesResponseType<ContentItemDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ContentItemDetailResponse>> Create(
        CreateTextNoteRequest request, [FromServices] ContentItemHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.CreateTextNoteAsync(request, cancellationToken);
        return result.IsFailure
            ? LocalizedProblem(result.Error!)
            : CreatedAtAction(nameof(Get), new { itemId = result.Value.Item.Id, version = "1" }, result.Value);
    }

    /// <summary>
    /// One version of an item with its full text (title and body in every language), review decisions and file metadata.
    /// The same read rules as the item: any content permission, the class scope, and only a version the caller may see;
    /// a version of another item, or one the caller may not see, is <c>404 content.version.not_found</c>.
    /// </summary>
    [HttpGet("{itemId:guid}/versions/{versionId:guid}")]
    [ProducesResponseType<ContentVersionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ContentVersionResponse>> GetVersion(
        Guid itemId, Guid versionId, [FromServices] ContentItemHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.GetVersionAsync(itemId, versionId, cancellationToken));

    /// <summary>
    /// One item with the versions the caller may see: every version's metadata, languages and review decisions; the full
    /// text (<c>translations</c>) only for the open (Draft or Submitted) and the Published version, <c>null</c> otherwise.
    /// </summary>
    [HttpGet("{itemId:guid}")]
    [ProducesResponseType<ContentItemDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ContentItemDetailResponse>> Get(
        Guid itemId, [FromServices] ContentItemHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.GetAsync(itemId, cancellationToken));

    /// <summary>Archives the item (final): only without a Draft, Submitted or Published version.</summary>
    [HttpPost("{itemId:guid}/archive")]
    [RequirePermission(Permissions.ContentWithdraw)]
    [ProducesResponseType<ContentItemDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ContentItemDetailResponse>> ArchiveItem(
        Guid itemId, ArchiveContentItemRequest request, [FromServices] ContentItemHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.ArchiveItemAsync(itemId, request, cancellationToken));

    /// <summary>
    /// C.2: sets or clears the item's free-preview designation (the item's version token is required). Setting it needs a
    /// Published version on a publishable anchor (<c>422 content.preview.not_published</c>,
    /// <c>content.anchor.not_published</c>, <c>content.anchor.edition_not_active</c>); the same value again changes nothing.
    /// </summary>
    [HttpPut("{itemId:guid}/preview")]
    [RequirePermission(Permissions.ContentPreview)]
    [ProducesResponseType<ContentItemDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ContentItemDetailResponse>> SetPreview(
        Guid itemId, SetContentPreviewRequest request, [FromServices] ContentItemHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.SetPreviewAsync(itemId, request, cancellationToken));

    /// <summary>A new Draft version copied from a visible earlier version (the item's version token is required).</summary>
    [HttpPost("{itemId:guid}/versions")]
    [RequirePermission(Permissions.ContentAuthor)]
    [ProducesResponseType<ContentItemDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ContentItemDetailResponse>> CreateVersion(
        Guid itemId, CreateContentVersionRequest request, [FromServices] ContentVersionHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.CreateVersionAsync(itemId, request, cancellationToken);
        return result.IsFailure
            ? LocalizedProblem(result.Error!)
            : CreatedAtAction(nameof(Get), new { itemId, version = "1" }, result.Value);
    }

    /// <summary>Replaces the translations of the caller's own Draft.</summary>
    [HttpPut("{itemId:guid}/versions/{versionId:guid}")]
    [RequirePermission(Permissions.ContentAuthor)]
    [ProducesResponseType<ContentItemDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ContentItemDetailResponse>> SaveDraft(
        Guid itemId, Guid versionId, SaveTextNoteDraftRequest request, [FromServices] ContentVersionHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.SaveDraftAsync(itemId, versionId, request, cancellationToken));

    /// <summary>Draft → Submitted (the author; a translation in the platform default language is required).</summary>
    [HttpPost("{itemId:guid}/versions/{versionId:guid}/submit")]
    [RequirePermission(Permissions.ContentAuthor)]
    [ProducesResponseType<ContentItemDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ContentItemDetailResponse>> Submit(
        Guid itemId, Guid versionId, ContentVersionActionRequest request, [FromServices] ContentVersionHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.SubmitAsync(itemId, versionId, request, cancellationToken));

    /// <summary>Submitted → Retracted (the author, before a review decision; final).</summary>
    [HttpPost("{itemId:guid}/versions/{versionId:guid}/retract")]
    [RequirePermission(Permissions.ContentAuthor)]
    [ProducesResponseType<ContentItemDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ContentItemDetailResponse>> Retract(
        Guid itemId, Guid versionId, ContentVersionActionRequest request, [FromServices] ContentVersionHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.RetractAsync(itemId, versionId, request, cancellationToken));

    /// <summary>Submitted → RevisionRequested with a comment (a reviewer who is not the author).</summary>
    [HttpPost("{itemId:guid}/versions/{versionId:guid}/request-revision")]
    [RequirePermission(Permissions.ContentReview)]
    [ProducesResponseType<ContentItemDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ContentItemDetailResponse>> RequestRevision(
        Guid itemId, Guid versionId, RequestContentRevisionRequest request, [FromServices] ContentVersionHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.RequestRevisionAsync(itemId, versionId, request, cancellationToken));

    /// <summary>
    /// Submitted → Published in one step (OB-38): a reviewer who is not the author; the anchor and every ancestor must
    /// be published and the edition Active. A previous Published version becomes Superseded.
    /// </summary>
    [HttpPost("{itemId:guid}/versions/{versionId:guid}/approve-and-publish")]
    [RequirePermission(Permissions.ContentReview)]
    [ProducesResponseType<ContentItemDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ContentItemDetailResponse>> ApproveAndPublish(
        Guid itemId, Guid versionId, ContentVersionActionRequest request, [FromServices] ContentVersionHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.ApproveAndPublishAsync(itemId, versionId, request, cancellationToken));

    /// <summary>Published → Withdrawn with a category and a reason (OB-40; no automatic restore).</summary>
    [HttpPost("{itemId:guid}/versions/{versionId:guid}/withdraw")]
    [RequirePermission(Permissions.ContentWithdraw)]
    [ProducesResponseType<ContentItemDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ContentItemDetailResponse>> Withdraw(
        Guid itemId, Guid versionId, WithdrawContentRequest request, [FromServices] ContentVersionHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.WithdrawAsync(itemId, versionId, request, cancellationToken));

    /// <summary>Superseded → Published again with a reason, only while nothing is published (a reviewer who is not the author).</summary>
    [HttpPost("{itemId:guid}/versions/{versionId:guid}/restore")]
    [RequirePermission(Permissions.ContentReview)]
    [ProducesResponseType<ContentItemDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ContentItemDetailResponse>> Restore(
        Guid itemId, Guid versionId, RestoreContentRequest request, [FromServices] ContentVersionHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.RestoreAsync(itemId, versionId, request, cancellationToken));

    /// <summary>Draft or Retracted → Archived (the author; final).</summary>
    [HttpPost("{itemId:guid}/versions/{versionId:guid}/archive")]
    [RequirePermission(Permissions.ContentAuthor)]
    [ProducesResponseType<ContentItemDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ContentItemDetailResponse>> ArchiveVersion(
        Guid itemId, Guid versionId, ContentVersionActionRequest request, [FromServices] ContentVersionHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.ArchiveVersionAsync(itemId, versionId, request, cancellationToken));

    private ActionResult<T> Answer<T>(Result<T> result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
