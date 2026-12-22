using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Assessment.Mistakes;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Assessment;

/// <summary>
/// L8a My mistakes and revision practice (owner decisions 1–9, 2026-12-20). <b>Student role only</b>
/// (<c>StudentOnly</c>); the Student is always the session's user and every read is limited to the Student's current
/// approved classes (another class is <c>404 academic.class.not_found</c>). Mistakes are MCQ only, one per question
/// version; a test's answers count only once its results are released. Revision follows the practice rules: an active
/// subscription entitlement or the free-preview exception (<c>403 content.subscription_required</c>), never a question
/// reserved for tests, and no answer key before submission. Never cached; writes need a frontend Origin and a CSRF token.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/me")]
[Authorize(Policy = AuthorizationPolicies.StudentOnly)]
public sealed class StudentMistakesController : ApiControllerBase
{
    /// <summary>The open, resolved and revisable mistakes of every approved class, in grade order.</summary>
    [HttpGet("mistakes/summary")]
    [ProducesResponseType<StudentMistakeSummaryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<StudentMistakeSummaryResponse>> Summary([FromServices] StudentMistakeHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await handler.SummaryAsync(cancellationToken));
    }

    /// <summary>The mistakes of one approved class, latest wrong answer first; <c>status</c>: <c>Open</c> or <c>Resolved</c>.</summary>
    [HttpGet("mistakes")]
    [ProducesResponseType<PagedResponse<StudentMistakeResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<StudentMistakeResponse>>> List(
        [FromQuery] StudentMistakeListRequest request, [FromServices] StudentMistakeHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.ListAsync(request, cancellationToken));

    /// <summary>
    /// Starts revision practice of an approved class (open mistakes that can be practised now, picked at random), or
    /// resumes the Student's unsubmitted one. <c>422 assessment.revision.no_questions</c> when none can be practised.
    /// </summary>
    [HttpPost("revision-attempts")]
    [ProducesResponseType<StudentRevisionAttemptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<StudentRevisionAttemptResponse>> Start(
        StartRevisionRequest request, [FromServices] StudentRevisionHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.StartAsync(request, cancellationToken));

    /// <summary>One of the Student's revision attempts: questions and options before submission; answers, grades, key and explanations after.</summary>
    [HttpGet("revision-attempts/{attemptId:guid}")]
    [ProducesResponseType<StudentRevisionAttemptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentRevisionAttemptResponse>> GetAttempt(
        Guid attemptId, [FromServices] StudentRevisionHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.GetAttemptAsync(attemptId, cancellationToken));

    /// <summary>Submits every answer at once; graded on the server and final (<c>409 assessment.revision.already_submitted</c> afterwards).</summary>
    [HttpPost("revision-attempts/{attemptId:guid}/submit")]
    [ProducesResponseType<StudentRevisionAttemptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StudentRevisionAttemptResponse>> Submit(
        Guid attemptId, SubmitQuizAttemptRequest request, [FromServices] StudentRevisionHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.SubmitAsync(attemptId, request, cancellationToken));

    private ActionResult<T> Answer<T>(Result<T> result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
