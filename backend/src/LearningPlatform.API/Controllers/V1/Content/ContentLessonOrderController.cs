using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Content.Order;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Content;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Content;

/// <summary>
/// L2.1 (owner decision B, 2026-12-17): the authors' order of the lessons (Active TextNote items) of one academic item:
/// <c>Class</c>, <c>Subject</c>, <c>Chapter</c>, <c>Topic</c> or <c>Subtopic</c> (exact names; anything else, an
/// unknown item or one outside the caller's class scope is <c>404 content.anchor.not_found</c>). Reading needs any
/// content permission (<c>403 auth.forbidden</c> otherwise); reordering needs <c>content.author</c>, is not reviewed, is
/// audited (<c>content.items_reordered</c>) and needs a frontend Origin and a CSRF token. Students read published lessons
/// in this order. Nothing is cached.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/content/anchors/{anchorKind}/{anchorId:guid}/lessons")]
public sealed class ContentLessonOrderController : ApiControllerBase
{
    /// <summary>The lessons of the academic item that the caller may see, first to last, and the order token.</summary>
    [HttpGet]
    [ProducesResponseType<ContentLessonOrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ContentLessonOrderResponse>> Get(
        string anchorKind, Guid anchorId, [FromServices] ContentLessonOrderHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.GetAsync(anchorKind, anchorId, cancellationToken));

    /// <summary>
    /// Puts those lessons in a new order: <c>itemIds</c> lists every one of them exactly once (<c>422
    /// content.order.items_mismatch</c> otherwise) and <c>version</c> is the token read with them (<c>409
    /// content.order.conflict</c> when the order or the set changed since). The same order again changes nothing.
    /// </summary>
    [HttpPut("order")]
    [RequirePermission(Permissions.ContentAuthor)]
    [ProducesResponseType<ContentLessonOrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ContentLessonOrderResponse>> Reorder(
        string anchorKind, Guid anchorId, ReorderContentLessonsRequest request, [FromServices] ContentLessonOrderHandlers handler,
        CancellationToken cancellationToken) =>
        Answer(await handler.ReorderAsync(anchorKind, anchorId, request, cancellationToken));

    private ActionResult<T> Answer<T>(Result<T> result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
