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
/// The L4 question bank (owner decisions of 2026-12-14): MCQ questions with one or several correct options, governed
/// like every content item. Only creating a question and saving its Draft need this controller; everything else (list
/// with <c>contentType=McqQuestion</c>, read, versions, submit, review, approve and publish, withdraw, restore, archive)
/// is the generic <c>/api/v1/content/items</c> API, which returns the question (with its answer key: admin only) as
/// <c>question</c> on each version that carries its text. A question can never be a free preview on its own
/// (<c>422 content.preview.not_supported</c>) and carries no files. Secure like the rest of the content API: the
/// permission named on each action, the class scope (404 outside it), the version token, CSRF and Origin checks, one
/// audit event per change in the same transaction.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/content/questions")]
public sealed class QuestionsController : ApiControllerBase
{
    /// <summary>Creates an McqQuestion item with its first Draft version (label and stem translations, difficulty, tags, options, explanations).</summary>
    [HttpPost]
    [RequirePermission(Permissions.ContentAuthor)]
    [ProducesResponseType<ContentItemDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ContentItemDetailResponse>> Create(
        CreateMcqQuestionRequest request, [FromServices] QuestionHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.CreateAsync(request, cancellationToken);
        return result.IsFailure
            ? LocalizedProblem(result.Error!)
            : CreatedAtAction(nameof(ContentItemsController.Get), "ContentItems", new { itemId = result.Value.Item.Id, version = "1" }, result.Value);
    }

    /// <summary>
    /// Replaces the whole question of the caller's own Draft (the version's token is required). A TextNote is <c>422
    /// content.item.wrong_content_type</c>. Whether every option has the platform default language is checked at submit
    /// (<c>422 content.question.incomplete</c>).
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
        Guid itemId, Guid versionId, SaveMcqQuestionDraftRequest request, [FromServices] QuestionHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.SaveDraftAsync(itemId, versionId, request, cancellationToken));

    /// <summary>
    /// OB-41: other questions of the class whose stem is exactly the same text (per language; case, spacing and Unicode
    /// form ignored) as this item's newest visible version. A warning only: nothing is merged or blocked. Any content
    /// permission; class scope.
    /// </summary>
    [HttpGet("{itemId:guid}/duplicates")]
    [ProducesResponseType<IReadOnlyList<QuestionDuplicateResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<IReadOnlyList<QuestionDuplicateResponse>>> Duplicates(
        Guid itemId, [FromServices] QuestionHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.DuplicatesAsync(itemId, cancellationToken));

    private ActionResult<T> Answer<T>(Result<T> result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
