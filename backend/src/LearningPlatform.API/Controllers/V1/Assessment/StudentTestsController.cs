using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.RateLimiting;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Assessment.Attempts;
using LearningPlatform.Application.Common.Abstractions;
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
/// <para>
/// L6.3: a test may also hold CQ questions, answered as typed plain text per sub-question (at most 5,000 characters,
/// autosaved). A test with CQs releases its results only through an explicit release once every CQ answer is graded; MCQ
/// and CQ results are reported separately, and model answers are shown only after release (marking guides never). Every
/// answer save (MCQ and CQ) counts towards a per-Student limit (<c>429 rate_limit.exceeded</c>) and has a request-size limit (<c>413 request.too_large</c>,
/// enforced by <c>RequestBodyLimitMiddleware</c> before the body is bound; a refused body never reaches the handler).
/// </para>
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
    /// L9a: the tests of every approved class that are open now or open within the next 14 days, by opening time, with the
    /// same state, access and results rule as the anchor list. Never a question or an unreleased result.
    /// </summary>
    [HttpGet("tests/upcoming")]
    [ProducesResponseType<PagedResponse<StudentTestResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResponse<StudentTestResponse>>> Upcoming(
        [FromQuery] StudentUpcomingTestListRequest request, [FromServices] StudentTestHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await handler.UpcomingAsync(request, cancellationToken));
    }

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
    [RequestSizeLimit(McqSaveMaxBytes)]
    [ProducesResponseType<StudentTestAttemptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<StudentTestAttemptResponse>> SaveAnswer(
        Guid attemptId,
        int position,
        SaveTestAnswerRequest request,
        [FromServices] StudentTestHandlers handler,
        [FromServices] TestAnswerSaveRateLimiter limiter,
        [FromServices] ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        if (await RejectedAsync(limiter, currentUser))
        {
            return new EmptyResult();
        }

        return Answer(await handler.SaveAnswerAsync(attemptId, position, request, cancellationToken));
    }

    /// <summary>
    /// L6.3: autosaves the typed answer to one sub-question of a CQ question (plain text, at most 5,000 characters after
    /// trimming; empty or null clears it) before the deadline. <c>409 assessment.test_attempt.finished</c> once the
    /// attempt has finished or its deadline has passed; <c>400 assessment.test_attempt.invalid_cq_answer</c> for a
    /// position or part not of the attempt or a too-long answer.
    /// </summary>
    [HttpPut("test-attempts/{attemptId:guid}/cq-answers/{position:int}/parts/{partId:guid}")]
    [RequestSizeLimit(CqSaveMaxBytes)]
    [ProducesResponseType<StudentTestAttemptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<StudentTestAttemptResponse>> SaveCqAnswer(
        Guid attemptId,
        int position,
        Guid partId,
        SaveTestCqAnswerRequest request,
        [FromServices] StudentTestHandlers handler,
        [FromServices] TestAnswerSaveRateLimiter limiter,
        [FromServices] ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        if (await RejectedAsync(limiter, currentUser))
        {
            return new EmptyResult();
        }

        return Answer(await handler.SaveCqAnswerAsync(attemptId, position, partId, request, cancellationToken));
    }

    /// <summary>Finishes the attempt with its saved answers (<c>409 assessment.test_attempt.finished</c> when already finished).</summary>
    [HttpPost("test-attempts/{attemptId:guid}/submit")]
    [ProducesResponseType<StudentTestAttemptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StudentTestAttemptResponse>> Submit(Guid attemptId, [FromServices] StudentTestHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.SubmitAsync(attemptId, cancellationToken));

    /// <summary>The MCQ save body: a handful of option ids.</summary>
    private const long McqSaveMaxBytes = 16 * 1024;

    /// <summary>The CQ save body: 5,000 characters, up to 6 bytes each when JSON-escaped (<c>\uXXXX</c>), and framing.</summary>
    private const long CqSaveMaxBytes = 64 * 1024;

    /// <summary>Every save counts, per Student (the session's id); writes the 429 when over the limit.</summary>
    private async Task<bool> RejectedAsync(TestAnswerSaveRateLimiter limiter, ICurrentUser currentUser)
    {
        Response.Headers.CacheControl = "no-store";
        if (currentUser.UserId is { } userId && !limiter.TryAcquire(userId, out var retryAfter))
        {
            await RateLimitingSetup.WriteRejectionAsync(HttpContext, retryAfter);
            return true;
        }

        return false;
    }

    private ActionResult<T> Answer<T>(Result<T> result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
