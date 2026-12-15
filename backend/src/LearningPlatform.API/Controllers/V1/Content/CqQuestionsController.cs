using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Content.Questions;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Content;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Content;

/// <summary>
/// L6.2 CQ authoring (owner decision L6-D11, 2026-12-15): creative questions with 1–10 sub-questions, each with marks
/// (1–20), prompts, model answers and optional marking guides, governed like every content item. Only creating a CQ and
/// saving its Draft need this controller; everything else (list with <c>contentType=CqQuestion</c>, read, versions,
/// submit, review, approve and publish, withdraw, restore, archive) is the generic <c>/api/v1/content/items</c> API,
/// which returns the CQ (with its model answers and marking guides: admin only) as <c>cqQuestion</c> on each version that
/// carries its text. A CQ is never a free preview (<c>422 content.preview.not_supported</c>), carries no files, and no
/// Student endpoint returns it. Secure like the rest of the content API: the permission named on each action, the class
/// scope (404 outside it), the version token, CSRF and Origin checks, one audit event per change in the same transaction.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/content/cq-questions")]
public sealed class CqQuestionsController : ApiControllerBase
{
    /// <summary>Creates a CqQuestion item with its first Draft version (label and stem translations, difficulty, tags, parts).</summary>
    [HttpPost]
    [RequirePermission(Permissions.ContentAuthor)]
    [ProducesResponseType<ContentItemDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ContentItemDetailResponse>> Create(
        CreateCqQuestionRequest request, [FromServices] CqQuestionHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.CreateAsync(request, cancellationToken);
        return result.IsFailure
            ? LocalizedProblem(result.Error!)
            : CreatedAtAction(nameof(ContentItemsController.Get), "ContentItems", new { itemId = result.Value.Item.Id, version = "1" }, result.Value);
    }

    /// <summary>
    /// Replaces the whole CQ of the caller's own Draft (the version's token is required). Another content type is <c>422
    /// content.item.wrong_content_type</c>. Whether every part has a prompt and a model answer in the platform default
    /// language is checked at submit (<c>422 content.cq_question.incomplete</c>).
    /// </summary>
    [HttpPut("{itemId:guid}/versions/{versionId:guid}")]
    [RequirePermission(Permissions.ContentAuthor)]
    [ProducesResponseType<ContentItemDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ContentItemDetailResponse>> SaveDraft(
        Guid itemId, Guid versionId, SaveCqQuestionDraftRequest request, [FromServices] CqQuestionHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.SaveDraftAsync(itemId, versionId, request, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
