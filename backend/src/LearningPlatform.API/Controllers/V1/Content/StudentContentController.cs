using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Content.Assets;
using LearningPlatform.Application.Content.Student;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Content;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace LearningPlatform.API.Controllers.V1.Content;

/// <summary>
/// Student content (C.2; owner requirement 2026-11-25, decisions of 2026-12-14): the published learning content of the
/// signed-in Student's approved classes. <b>Student role only</b> (<c>StudentOnly</c>; staff use the admin content API,
/// so they get <c>403</c>); no session is <c>401</c>. The Student is always the session's user; the class scope comes
/// from Security on every request (approved access, an active account, a confirmed email). Anything outside it,
/// unpublished, archived or below a hidden academic item is answered as not found (<c>404</c>). Premium content needs an
/// active subscription entitlement as a second, independent check; until subscriptions exist only free previews are
/// readable, and any other item is <c>403 content.subscription_required</c> without its text. Lists carry titles and
/// lesson kinds only, in the authors' order (L2.1). Files (L2.1) are listed and served only with an active entitlement
/// and only for the published version; a free preview never opens them (OB-7). Read-only and never cached
/// (<c>Cache-Control: no-store</c>).
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/me/content")]
[Authorize(Policy = AuthorizationPolicies.StudentOnly)]
public sealed class StudentContentController : ApiControllerBase
{
    /// <summary>
    /// The published items of one Class, Subject, Chapter, Topic or Subtopic of an approved class, oldest first, each with
    /// its access (<c>Preview</c>, <c>Subscribed</c> or <c>Locked</c>) and title; <c>404 content.anchor.not_found</c>
    /// for an anchor that is not visible to the Student.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<StudentContentItemResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<StudentContentItemResponse>>> List(
        [FromQuery] StudentContentListRequest request, [FromServices] StudentContentHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.ListAsync(request, cancellationToken));

    /// <summary>
    /// The published text of a free preview (or of an item covered by a subscription); <c>403
    /// content.subscription_required</c> for a locked item, <c>404 content.item.not_found</c> for anything not visible.
    /// </summary>
    [HttpGet("items/{itemId:guid}")]
    [ProducesResponseType<StudentContentItemDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentContentItemDetailResponse>> Get(
        Guid itemId, [FromServices] StudentContentHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.GetAsync(itemId, cancellationToken));

    /// <summary>
    /// L2.1: streams one file of the lesson's published version as an attachment (its stored type; never inline, never
    /// cached). <c>404 content.item.not_found</c> for a lesson that is not visible; <c>403 content.subscription_required</c>
    /// without an active entitlement (a free preview included: OB-7); <c>404 content.asset.not_found</c> for anything but
    /// a file of the published version; <c>503 content.asset.storage_unavailable</c> when storage is unavailable.
    /// </summary>
    [HttpGet("items/{itemId:guid}/files/{assetId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> DownloadFile(
        Guid itemId, Guid assetId, [FromServices] StudentContentHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.OpenFileAsync(itemId, assetId, cancellationToken);
        if (result.IsFailure)
        {
            return LocalizedProblem(result.Error!);
        }

        // The same response hardening as the admin download (ContentAssetsController).
        var asset = result.Value.Asset;
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileNameStar = asset.FileName }.ToString();
        return new FileStreamResult(result.Value.Content, ContentAssetFiles.MediaType(asset.Kind)) { EnableRangeProcessing = false };
    }

    private ActionResult<T> Answer<T>(Result<T> result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
