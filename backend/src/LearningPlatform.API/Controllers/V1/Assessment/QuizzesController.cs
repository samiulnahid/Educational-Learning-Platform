using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Assessment.Quizzes;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Common;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Assessment;

/// <summary>
/// L5 practice quizzes, admin side (owner decisions of 2026-12-14). A quiz is a set of rules (how many published MCQ
/// questions of which difficulty, at or below its academic anchor); every Student attempt picks its own questions and
/// shuffles them and their options. Writes need <c>quiz.manage</c> (AcademicAdmin only, OB-59; SuperAdmin), the preview
/// designation <c>content.preview</c>; reads need either (<c>403 auth.forbidden</c>). Reviewer ≠ author, for every role
/// (SuperAdmin included): only the quiz's author edits its Draft (<c>403 assessment.quiz.author_only</c>), and only a
/// different <c>quiz.manage</c> holder publishes it (<c>422 assessment.quiz.self_publish_forbidden</c> for the author).
/// Quizzes outside the caller's class scope are answered as not found. Every write takes the quiz's <c>version</c> token (<c>409
/// assessment.quiz.version_conflict</c>), needs a frontend Origin and a CSRF token, and is audited in the same
/// transaction. Nothing is deleted.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/quizzes")]
public sealed class QuizzesController : ApiControllerBase
{
    /// <summary>The quizzes of one anchor (every status), newest first, each rule with the number of published questions that match it now.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<QuizResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<QuizResponse>>> List(
        [FromQuery] QuizListRequest request, [FromServices] QuizHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.ListAsync(request, cancellationToken));

    [HttpGet("{quizId:guid}")]
    [ProducesResponseType<QuizResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<QuizResponse>> Get(Guid quizId, [FromServices] QuizHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.GetAsync(quizId, cancellationToken));

    /// <summary>Creates a Draft quiz (the anchor need not be published yet; publishing checks it).</summary>
    [HttpPost]
    [RequirePermission(Permissions.QuizManage)]
    [ProducesResponseType<QuizResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<QuizResponse>> Create(CreateQuizRequest request, [FromServices] QuizHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.CreateAsync(request, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : CreatedAtAction(nameof(Get), new { quizId = result.Value.Id, version = "1" }, result.Value);
    }

    /// <summary>
    /// Replaces the texts and rules of a Draft quiz (<c>422 assessment.quiz.not_editable</c> otherwise). Only the quiz's
    /// author: anyone else, SuperAdmin included, receives <c>403 assessment.quiz.author_only</c>.
    /// </summary>
    [HttpPut("{quizId:guid}")]
    [RequirePermission(Permissions.QuizManage)]
    [ProducesResponseType<QuizResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<QuizResponse>> Update(Guid quizId, UpdateQuizRequest request, [FromServices] QuizHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.UpdateAsync(quizId, request, cancellationToken));

    /// <summary>
    /// Publishes a Draft: the review step. The caller must be a different <c>quiz.manage</c> holder than the quiz's author;
    /// the author, SuperAdmin included, receives <c>422 assessment.quiz.self_publish_forbidden</c>. The caller is recorded
    /// as the quiz's publisher (<c>publishedBy</c>) until it is unpublished or archived, so every republish needs a
    /// reviewer again. The anchor must be publishable, a title must exist in the platform default language and the
    /// published question pool must fill the rules now (<c>422 assessment.quiz.not_enough_questions</c>).
    /// </summary>
    [HttpPost("{quizId:guid}/publish")]
    [RequirePermission(Permissions.QuizManage)]
    [ProducesResponseType<QuizResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<QuizResponse>> Publish(Guid quizId, QuizActionRequest request, [FromServices] QuizHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.PublishAsync(quizId, request, cancellationToken));

    /// <summary>Returns a Published quiz to Draft (its preview designation and its publisher are cleared; submitted results stay).</summary>
    [HttpPost("{quizId:guid}/unpublish")]
    [RequirePermission(Permissions.QuizManage)]
    [ProducesResponseType<QuizResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<QuizResponse>> Unpublish(Guid quizId, QuizActionRequest request, [FromServices] QuizHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.UnpublishAsync(quizId, request, cancellationToken));

    /// <summary>Archives the quiz (final; its publisher is cleared; its attempts and results stay).</summary>
    [HttpPost("{quizId:guid}/archive")]
    [RequirePermission(Permissions.QuizManage)]
    [ProducesResponseType<QuizResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<QuizResponse>> Archive(Guid quizId, QuizActionRequest request, [FromServices] QuizHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.ArchiveAsync(quizId, request, cancellationToken));

    /// <summary>Sets (Published quizzes only) or clears the free-preview designation.</summary>
    [HttpPut("{quizId:guid}/preview")]
    [RequirePermission(Permissions.ContentPreview)]
    [ProducesResponseType<QuizResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<QuizResponse>> SetPreview(Guid quizId, SetQuizPreviewRequest request, [FromServices] QuizHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.SetPreviewAsync(quizId, request, cancellationToken));

    private ActionResult<T> Answer<T>(Result<T> result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
