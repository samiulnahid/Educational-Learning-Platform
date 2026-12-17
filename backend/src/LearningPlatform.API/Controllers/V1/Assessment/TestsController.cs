using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Assessment.Tests;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Common;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Assessment;

/// <summary>
/// L6.1 timed and scheduled MCQ tests, admin side (owner decisions of 2026-12-15). A test is a fixed list of MCQ
/// questions, a duration, an availability window (UTC instants) and an attempt limit; publishing pins each question's
/// current published version, and every Student sees the questions and options in their own random order. Writes need
/// <c>exam.manage</c> (AcademicAdmin only, OB-59; SuperAdmin), the preview designation <c>content.preview</c>; reads
/// need either (<c>403 auth.forbidden</c>). Reviewer ≠ author, for every role (SuperAdmin included): only the test's
/// author edits its Draft (<c>403 assessment.test.author_only</c>), and only a different <c>exam.manage</c> holder
/// publishes it (<c>422 assessment.test.self_publish_forbidden</c>). Every question must be reserved for tests before
/// publishing; reserved questions are never offered in practice quizzes. Tests outside the caller's class scope are
/// answered as not found. Every write takes the test's <c>version</c> token (<c>409 assessment.test.version_conflict</c>),
/// needs a frontend Origin and a CSRF token, and is audited in the same transaction. Nothing is deleted.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/tests")]
public sealed class TestsController : ApiControllerBase
{
    /// <summary>The tests of one anchor (every status), newest first.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<TestResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<TestResponse>>> List(
        [FromQuery] TestListRequest request, [FromServices] TestHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.ListAsync(request, cancellationToken));

    /// <summary>The published MCQ questions at or below an anchor that a test of it may use, with their reservation.</summary>
    [HttpGet("question-candidates")]
    [RequirePermission(Permissions.ExamManage)]
    [ProducesResponseType<IReadOnlyList<TestQuestionCandidateResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<TestQuestionCandidateResponse>>> Candidates(
        [FromQuery] TestQuestionCandidateListRequest request, [FromServices] TestHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.CandidatesAsync(request, cancellationToken));

    [HttpGet("{testId:guid}")]
    [ProducesResponseType<TestResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TestResponse>> Get(Guid testId, [FromServices] TestHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.GetAsync(testId, cancellationToken));

    /// <summary>
    /// Creates a Draft test (the anchor need not be published yet; publishing checks it). Every question item must be an
    /// active MCQ question of the anchor's class (<c>422 assessment.test.question_invalid</c>).
    /// </summary>
    [HttpPost]
    [RequirePermission(Permissions.ExamManage)]
    [ProducesResponseType<TestResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TestResponse>> Create(CreateTestRequest request, [FromServices] TestHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.CreateAsync(request, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : CreatedAtAction(nameof(Get), new { testId = result.Value.Id, version = "1" }, result.Value);
    }

    /// <summary>
    /// Replaces the texts, schedule, attempt limit and questions of a Draft test (<c>422 assessment.test.not_editable</c>
    /// otherwise). Only the test's author: anyone else, SuperAdmin included, receives <c>403 assessment.test.author_only</c>.
    /// </summary>
    [HttpPut("{testId:guid}")]
    [RequirePermission(Permissions.ExamManage)]
    [ProducesResponseType<TestResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TestResponse>> Update(Guid testId, UpdateTestRequest request, [FromServices] TestHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.UpdateAsync(testId, request, cancellationToken));

    /// <summary>
    /// Publishes a Draft: the review step, by a different <c>exam.manage</c> holder than the author. Needs a publishable
    /// anchor, a title in the platform default language, a window that has not closed (<c>422
    /// assessment.test.window_passed</c>), and every question published at or below the anchor (<c>422
    /// assessment.test.question_unavailable</c>) and reserved for tests (<c>422 assessment.test.question_not_reserved</c>);
    /// pins each question's current published version.
    /// </summary>
    [HttpPost("{testId:guid}/publish")]
    [RequirePermission(Permissions.ExamManage)]
    [ProducesResponseType<TestResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TestResponse>> Publish(Guid testId, TestActionRequest request, [FromServices] TestHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.PublishAsync(testId, request, cancellationToken));

    /// <summary>
    /// Back to Draft, only while no Student has started it (<c>422 assessment.test.has_attempts</c>); clears the pins, the
    /// preview designation and the publisher.
    /// </summary>
    [HttpPost("{testId:guid}/unpublish")]
    [RequirePermission(Permissions.ExamManage)]
    [ProducesResponseType<TestResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TestResponse>> Unpublish(Guid testId, TestActionRequest request, [FromServices] TestHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.UnpublishAsync(testId, request, cancellationToken));

    /// <summary>
    /// L6.3 (L6-D17): releases the results of a test with CQ questions (final). Only once the window has closed (<c>422
    /// assessment.test.release_window_open</c>) and every CQ answer is graded (<c>422 assessment.test.release_ungraded</c>);
    /// an MCQ-only test releases at its close (<c>422 assessment.test.release_not_needed</c>); <c>409
    /// assessment.test.already_released</c> when released.
    /// </summary>
    [HttpPost("{testId:guid}/release-results")]
    [RequirePermission(Permissions.ExamManage)]
    [ProducesResponseType<TestResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TestResponse>> ReleaseResults(Guid testId, TestActionRequest request, [FromServices] TestHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.ReleaseResultsAsync(testId, request, cancellationToken));

    /// <summary>Archives the test (final); its attempts and results stay.</summary>
    [HttpPost("{testId:guid}/archive")]
    [RequirePermission(Permissions.ExamManage)]
    [ProducesResponseType<TestResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TestResponse>> Archive(Guid testId, TestActionRequest request, [FromServices] TestHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.ArchiveAsync(testId, request, cancellationToken));

    /// <summary>Sets (Published tests only) or clears the free-preview designation.</summary>
    [HttpPut("{testId:guid}/preview")]
    [RequirePermission(Permissions.ContentPreview)]
    [ProducesResponseType<TestResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TestResponse>> SetPreview(Guid testId, SetTestPreviewRequest request, [FromServices] TestHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.SetPreviewAsync(testId, request, cancellationToken));

    /// <summary>
    /// Reserves an MCQ question for tests (never offered in practice quizzes) or releases it. A release is refused while a
    /// published test whose window has not closed uses it (<c>422 assessment.reservation.in_use</c>).
    /// </summary>
    [HttpPut("question-reservations/{itemId:guid}")]
    [RequirePermission(Permissions.ExamManage)]
    [ProducesResponseType<QuestionReservationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<QuestionReservationResponse>> SetReservation(
        Guid itemId, SetQuestionReservationRequest request, [FromServices] TestHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.SetReservationAsync(itemId, request, cancellationToken));

    private ActionResult<T> Answer<T>(Result<T> result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
