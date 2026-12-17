using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Assessment.Grading;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Assessment;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Assessment;

/// <summary>
/// L6.3 manual grading of CQ answers in timed tests (L6-D13). One assigned grader per attempt: an <c>exam.grade</c> holder
/// with access to the test's class claims a finished attempt (<c>409 assessment.grading.already_assigned</c> when
/// another grader holds it) and grades each sub-question with whole marks from 0 to its maximum and an optional comment
/// of at most 2,000 characters. Grading is blind: no response carries the Student's identity. The author of a CQ never
/// grades answers to it (<c>422 assessment.grading.own_cq</c>). Grades may change until the test's results are released
/// and are immutable after (<c>422 assessment.grading.released</c>). Every assignment and grade is audited without
/// answer or comment text. Attempts outside the caller's class scope are not found. Never cached; writes need a
/// frontend Origin and a CSRF token.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}")]
public sealed class GradingController : ApiControllerBase
{
    /// <summary>
    /// The grading queue of one test (<c>exam.grade</c> or <c>exam.manage</c>): every finished attempt with its grader
    /// and progress, never the Student's identity. Attempts past their deadline are finished first.
    /// </summary>
    [HttpGet("tests/{testId:guid}/grading")]
    [ProducesResponseType<TestGradingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TestGradingResponse>> TestGrading(Guid testId, [FromServices] CqGradingHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.TestGradingAsync(testId, cancellationToken));

    /// <summary>One attempt's CQ answers with prompts, model answers and marking guides, for its assigned grader only (<c>403 assessment.grading.not_assigned</c>).</summary>
    [HttpGet("grading/attempts/{attemptId:guid}")]
    [RequirePermission(Permissions.ExamGrade)]
    [ProducesResponseType<GradingAttemptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GradingAttemptResponse>> GetAttempt(Guid attemptId, [FromServices] CqGradingHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.GetAttemptAsync(attemptId, cancellationToken));

    /// <summary>
    /// Claims a finished attempt with CQ answers for the caller (idempotent for its grader). <c>422
    /// assessment.grading.attempt_not_finished</c>, <c>assessment.grading.no_cq</c>, <c>assessment.grading.own_cq</c> or
    /// <c>assessment.grading.released</c>; <c>409 assessment.grading.already_assigned</c>.
    /// </summary>
    [HttpPost("grading/attempts/{attemptId:guid}/claim")]
    [RequirePermission(Permissions.ExamGrade)]
    [ProducesResponseType<GradingAttemptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<GradingAttemptResponse>> Claim(Guid attemptId, [FromServices] CqGradingHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.ClaimAsync(attemptId, cancellationToken));

    /// <summary>
    /// Releases the attempt's grader assignment (its grader, or an <c>exam.manage</c> holder); the grades given stay.
    /// Answers with the test's grading queue.
    /// </summary>
    [HttpPost("grading/attempts/{attemptId:guid}/unassign")]
    [ProducesResponseType<TestGradingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TestGradingResponse>> Unassign(Guid attemptId, [FromServices] CqGradingHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.UnassignAsync(attemptId, cancellationToken));

    /// <summary>
    /// Grades (or regrades) one sub-question of the attempt, by its assigned grader. <c>400
    /// assessment.grading.invalid_grade</c> for marks outside 0..maximum or a comment over 2,000 characters.
    /// </summary>
    [HttpPut("grading/attempts/{attemptId:guid}/parts/{partId:guid}")]
    [RequirePermission(Permissions.ExamGrade)]
    [ProducesResponseType<GradingAttemptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<GradingAttemptResponse>> Grade(
        Guid attemptId, Guid partId, GradeCqPartRequest request, [FromServices] CqGradingHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.GradeAsync(attemptId, partId, request, cancellationToken));

    private ActionResult<T> Answer<T>(Result<T> result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
