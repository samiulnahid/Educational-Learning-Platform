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
/// L5 practice for Students (owner decisions of 2026-12-14). <b>Student role only</b> (<c>StudentOnly</c>); the Student
/// is always the session's user. The same rules as C.2 lessons: a quiz outside the approved classes, unpublished or below
/// a hidden academic item is <c>404</c>; an in-scope quiz needs an active subscription entitlement unless it is a free
/// preview (<c>403 content.subscription_required</c>; until subscriptions exist only preview quizzes can be taken). The
/// answer key and explanations are never sent before an attempt is submitted. Never cached; writes need a frontend
/// Origin and a CSRF token.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/me")]
[Authorize(Policy = AuthorizationPolicies.StudentOnly)]
public sealed class StudentQuizzesController : ApiControllerBase
{
    /// <summary>The published quizzes of one visible anchor of an approved class, oldest first, with access and the Student's progress.</summary>
    [HttpGet("quizzes")]
    [ProducesResponseType<PagedResponse<StudentQuizResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<StudentQuizResponse>>> List(
        [FromQuery] StudentQuizListRequest request, [FromServices] StudentQuizHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.ListAsync(request, cancellationToken));

    /// <summary>
    /// Starts an attempt (questions picked and shuffled now, options shuffled per question) or resumes the Student's
    /// InProgress attempt of the quiz. <c>409 assessment.attempt.questions_changed</c> when a picked question was withdrawn
    /// meanwhile (try again).
    /// </summary>
    [HttpPost("quizzes/{quizId:guid}/attempts")]
    [ProducesResponseType<StudentQuizAttemptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<StudentQuizAttemptResponse>> Start(Guid quizId, [FromServices] StudentQuizHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.StartAsync(quizId, cancellationToken));

    /// <summary>One of the Student's attempts: questions and options before submission; the answers, grades, key and explanations after.</summary>
    [HttpGet("quiz-attempts/{attemptId:guid}")]
    [ProducesResponseType<StudentQuizAttemptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentQuizAttemptResponse>> GetAttempt(Guid attemptId, [FromServices] StudentQuizHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.GetAttemptAsync(attemptId, cancellationToken));

    /// <summary>
    /// Submits every answer at once; graded on the server and final (<c>409 assessment.attempt.already_submitted</c>
    /// afterwards). An answer naming an unknown question or option is <c>400 assessment.attempt.invalid_answer</c>.
    /// </summary>
    [HttpPost("quiz-attempts/{attemptId:guid}/submit")]
    [ProducesResponseType<StudentQuizAttemptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StudentQuizAttemptResponse>> Submit(
        Guid attemptId, SubmitQuizAttemptRequest request, [FromServices] StudentQuizHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.SubmitAsync(attemptId, request, cancellationToken));

    private ActionResult<T> Answer<T>(Result<T> result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
