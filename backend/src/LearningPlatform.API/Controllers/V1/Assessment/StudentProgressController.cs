using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Assessment.Progress;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Assessment;

/// <summary>
/// L7a "My results and progress" (owner decisions D1–D6, 2026-12-20). <b>Student role only</b> (<c>StudentOnly</c>); the
/// Student is always the session's user and every read is limited to the Student's current approved classes (a class
/// outside them is <c>404 academic.class.not_found</c>). Read-only, no subscription entitlement needed (D5). Practice
/// quizzes and tests only, as raw counts; test numbers only once released; MCQ counts and CQ marks separate. No question
/// text, options, answer keys or explanations. Never cached.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/me")]
[Authorize(Policy = AuthorizationPolicies.StudentOnly)]
public sealed class StudentProgressController : ApiControllerBase
{
    /// <summary>The totals of each approved class in grade order (an empty list without an approved class).</summary>
    [HttpGet("progress")]
    [ProducesResponseType<StudentProgressSummaryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<StudentProgressSummaryResponse>> Summary([FromServices] StudentProgressHandlers handler, CancellationToken cancellationToken) =>
        Answer(Result<StudentProgressSummaryResponse>.Success(await handler.SummaryAsync(cancellationToken)));

    /// <summary>An approved class: its totals and those of its visible subjects, chapters and topics in display order.</summary>
    [HttpGet("progress/classes/{classId:guid}")]
    [ProducesResponseType<StudentClassProgressResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentClassProgressResponse>> Class(Guid classId, [FromServices] StudentProgressHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.ClassAsync(classId, cancellationToken));

    /// <summary>The Student's quiz and test attempts, newest first; <c>kind</c> (<c>Quiz</c> or <c>Test</c>) and <c>classId</c> filter.</summary>
    [HttpGet("attempts")]
    [ProducesResponseType<PagedResponse<StudentAttemptHistoryItemResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<StudentAttemptHistoryItemResponse>>> History(
        [FromQuery] StudentAttemptListRequest request, [FromServices] StudentProgressHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.HistoryAsync(request, cancellationToken));

    private ActionResult<T> Answer<T>(Result<T> result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
