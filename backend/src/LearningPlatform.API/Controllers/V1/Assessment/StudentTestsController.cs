using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Assessment.Attempts;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Assessment;

/// <summary>
/// L6.1 timed tests for Students (owner decisions of 2026-12-15). <b>Student role only</b> (<c>StudentOnly</c>); the
/// Student is always the session's user and every attempt route answers another Student's attempt as not found. Access
/// as for quizzes: a test outside the approved classes, unpublished or below a hidden academic item is <c>404</c>; an
/// in-scope test needs an active subscription entitlement unless it is a free preview (<c>403
/// content.subscription_required</c>). The server's clock is the only authority: an attempt runs until
/// <c>min(start + duration, window close)</c> with no grace period, and is finished with its saved answers at that
/// deadline. Scores, the answer key and explanations are released only after the window closes. Never cached; writes need
/// a frontend Origin and a CSRF token.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/me")]
[Authorize(Policy = AuthorizationPolicies.StudentOnly)]
public sealed class StudentTestsController : ApiControllerBase
{
    /// <summary>The published tests of one visible anchor of an approved class, by opening time, with state, access and the Student's attempts.</summary>
    [HttpGet("tests")]
    [ProducesResponseType<PagedResponse<StudentTestResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<StudentTestResponse>>> List(
        [FromQuery] StudentTestListRequest request, [FromServices] StudentTestHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.ListAsync(request, cancellationToken));

    /// <summary>
    /// Starts an attempt (questions and options shuffled for this attempt) or resumes the Student's InProgress one.
    /// <c>422 assessment.test.not_open</c>, <c>assessment.test.closed</c> or <c>assessment.test.attempt_limit_reached</c>
    /// when no attempt may start; <c>409 assessment.test.questions_changed</c> when a question was withdrawn or corrected.
    /// </summary>
    [HttpPost("tests/{testId:guid}/attempts")]
    [ProducesResponseType<StudentTestAttemptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<StudentTestAttemptResponse>> Start(Guid testId, [FromServices] StudentTestHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.StartAsync(testId, cancellationToken));

    /// <summary>One of the Student's attempts: the questions and saved answers while InProgress; the results once released.</summary>
    [HttpGet("test-attempts/{attemptId:guid}")]
    [ProducesResponseType<StudentTestAttemptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentTestAttemptResponse>> GetAttempt(Guid attemptId, [FromServices] StudentTestHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.GetAttemptAsync(attemptId, cancellationToken));

    /// <summary>
    /// Saves the selection of one question (an empty list clears it) before the deadline. <c>409
    /// assessment.test_attempt.finished</c> once the attempt has finished or its deadline has passed;
    /// <c>400 assessment.test_attempt.invalid_answer</c> for a position or option not of the attempt.
    /// </summary>
    [HttpPut("test-attempts/{attemptId:guid}/answers/{position:int}")]
    [ProducesResponseType<StudentTestAttemptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StudentTestAttemptResponse>> SaveAnswer(
        Guid attemptId, int position, SaveTestAnswerRequest request, [FromServices] StudentTestHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.SaveAnswerAsync(attemptId, position, request, cancellationToken));

    /// <summary>Finishes the attempt with its saved answers (<c>409 assessment.test_attempt.finished</c> when already finished).</summary>
    [HttpPost("test-attempts/{attemptId:guid}/submit")]
    [ProducesResponseType<StudentTestAttemptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StudentTestAttemptResponse>> Submit(Guid attemptId, [FromServices] StudentTestHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.SubmitAsync(attemptId, cancellationToken));

    private ActionResult<T> Answer<T>(Result<T> result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
