using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Content.Videos;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Content;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Content;

/// <summary>
/// L3.1 video lessons (owner decisions D1–D3, 2026-12-18): a governed content type on a Topic or Subtopic only (another
/// anchor is <c>422 content.video.anchor_not_allowed</c>), with a title and description per language and one provider
/// video per version. Only what is video-specific lives here; listing (<c>contentType=Video</c>), reading, versions,
/// submit, review, approve and publish, withdraw, restore and archive are the generic <c>/api/v1/content/items</c> API,
/// which returns the version's video as <c>video</c>. A version is submitted, approved and published (and restored) only
/// with a Ready video (<c>422 content.video.not_ready</c>; the database enforces it too).
/// <para>
/// Uploads go straight to the video provider: <c>upload</c> reserves a video for the caller's own Draft and answers a
/// one-time upload address; the browser never names a provider video. <c>refresh</c> asks the provider for the
/// processing status. No provider configured, or a provider failure, is <c>503 content.video.provider_unavailable</c>.
/// </para>
/// A video is never a free preview, carries no files, has no lesson order and no Student endpoint returns it (Student
/// playback is L3.2+). Secure like the rest of the content API: the permission named on each action (reads: any content
/// permission), the class scope (404 outside it), the version token, CSRF and Origin checks, one audit event per change
/// in the same transaction; responses are never cached.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/content/videos")]
public sealed class ContentVideosController : ApiControllerBase
{
    /// <summary>Creates a Video item with its first Draft version (title and description translations).</summary>
    [HttpPost]
    [RequirePermission(Permissions.ContentAuthor)]
    [ProducesResponseType<ContentItemDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ContentItemDetailResponse>> Create(
        CreateVideoRequest request, [FromServices] ContentVideoHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.CreateAsync(request, cancellationToken);
        return result.IsFailure
            ? LocalizedProblem(result.Error!)
            : CreatedAtAction(nameof(ContentItemsController.Get), "ContentItems", new { itemId = result.Value.Item.Id, version = "1" }, result.Value);
    }

    /// <summary>Replaces the title and description translations of the caller's own Draft (the version's token is required).</summary>
    [HttpPut("{itemId:guid}/versions/{versionId:guid}")]
    [RequirePermission(Permissions.ContentAuthor)]
    [ProducesResponseType<ContentItemDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ContentItemDetailResponse>> SaveDraft(
        Guid itemId, Guid versionId, SaveVideoDraftRequest request, [FromServices] ContentVideoHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.SaveDraftAsync(itemId, versionId, request, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }

    /// <summary>
    /// Reserves a new video for the caller's own Draft (the version's token is required) and answers its one-time upload
    /// address; the new video replaces the Draft's earlier one. A second request while one is still being reserved is
    /// <c>409 content.video.upload_in_progress</c>. The upload limits are the platform's (defaults 2 GB, 60 minutes); the
    /// request names the file's exact size (L3.2a: the resumable upload is created for it), and a file over the limit is
    /// <c>400 content.video.too_large</c> before the provider is asked.
    /// </summary>
    [HttpPost("{itemId:guid}/versions/{versionId:guid}/upload")]
    [RequirePermission(Permissions.ContentAuthor)]
    [ProducesResponseType<ContentVideoUploadResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ContentVideoUploadResponse>> ReserveUpload(
        Guid itemId, Guid versionId, ReserveVideoUploadRequest request, [FromServices] ContentVideoHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.ReserveUploadAsync(itemId, versionId, request, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }

    /// <summary>
    /// Asks the provider for the processing status of the version's video and records a change (audited). Any content
    /// permission; the version must be visible to the caller. A finished video answers its recorded status.
    /// </summary>
    [HttpPost("{itemId:guid}/versions/{versionId:guid}/refresh")]
    [ProducesResponseType<ContentVideoResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ContentVideoResponse>> Refresh(
        Guid itemId, Guid versionId, [FromServices] ContentVideoHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.RefreshAsync(itemId, versionId, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }

    /// <summary>Removes the video of the caller's own Draft (the video record is kept for the provider clean-up).</summary>
    [HttpDelete("{itemId:guid}/versions/{versionId:guid}/video")]
    [RequirePermission(Permissions.ContentAuthor)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Remove(
        Guid itemId, Guid versionId, [FromServices] ContentVideoHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.RemoveAsync(itemId, versionId, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : NoContent();
    }

    /// <summary>
    /// A short-lived staff preview of the version's Ready video (any content permission; the version must be visible to
    /// the caller, so a reviewer previews exactly what was submitted). Not a Student playback.
    /// </summary>
    [HttpPost("{itemId:guid}/versions/{versionId:guid}/preview")]
    [ProducesResponseType<ContentVideoPreviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ContentVideoPreviewResponse>> Preview(
        Guid itemId, Guid versionId, [FromServices] ContentVideoHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.PreviewAsync(itemId, versionId, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
