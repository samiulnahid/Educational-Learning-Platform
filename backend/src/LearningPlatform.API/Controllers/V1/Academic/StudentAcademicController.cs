using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Academic.StudentBrowsing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Contracts.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Academic;

/// <summary>
/// Student academic browsing (C.1a; L1 decision B4; owner scope 2026-11-25): the published structure of the signed-in
/// Student's approved classes, names and metadata only, with no subscription, loaded level by level so that every
/// response is bounded (pages of at most 100 items; at most 100 subtopics per topic). <b>Student role only</b>
/// (<c>StudentOnly</c>; staff keep their administrative interfaces, so they get <c>403</c>); no session is <c>401</c>.
/// The Student is always the session's user, never an id from the client; the class scope comes from Security
/// (approved access, an active account, a confirmed email) on every request and is applied inside every query. Items
/// outside it, hidden or missing are answered alike (<c>404</c>). Read-only and never cached (<c>Cache-Control:
/// no-store</c>).
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/me/academic")]
[Authorize(Policy = AuthorizationPolicies.StudentOnly)]
public sealed class StudentAcademicController : ApiControllerBase
{
    /// <summary>The signed-in Student's approved classes in grade order; an empty list without approved access.</summary>
    [HttpGet("classes")]
    [ProducesResponseType<PagedResponse<StudentClassResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResponse<StudentClassResponse>>> ListClasses(
        [FromQuery] AcademicPageRequest request,
        [FromServices] ListMyClassesHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await handler.HandleAsync(request, cancellationToken));
    }

    /// <summary>The visible subjects of an approved class in display order; <c>404</c> for any other class.</summary>
    [HttpGet("classes/{classId:guid}/subjects")]
    [ProducesResponseType<PagedResponse<StudentSubjectResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<StudentSubjectResponse>>> ListSubjects(
        Guid classId,
        [FromQuery] AcademicPageRequest request,
        [FromServices] ListMySubjectsHandler handler,
        CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(classId, request, cancellationToken));

    /// <summary>A visible subject of an approved class, with its class grade; <c>404</c> for any other subject.</summary>
    [HttpGet("subjects/{subjectId:guid}")]
    [ProducesResponseType<StudentSubjectDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentSubjectDetailResponse>> GetSubject(
        Guid subjectId,
        [FromServices] GetMySubjectHandler handler,
        CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(subjectId, cancellationToken));

    /// <summary>The visible chapters of a visible subject in display order; <c>404</c> when the subject is not visible.</summary>
    [HttpGet("subjects/{subjectId:guid}/chapters")]
    [ProducesResponseType<PagedResponse<StudentChapterResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<StudentChapterResponse>>> ListChapters(
        Guid subjectId,
        [FromQuery] AcademicPageRequest request,
        [FromServices] ListMyChaptersHandler handler,
        CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(subjectId, request, cancellationToken));

    /// <summary>A visible chapter with its subject and class; <c>404</c> for any other chapter.</summary>
    [HttpGet("chapters/{chapterId:guid}")]
    [ProducesResponseType<StudentChapterDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentChapterDetailResponse>> GetChapter(
        Guid chapterId,
        [FromServices] GetMyChapterHandler handler,
        CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(chapterId, cancellationToken));

    /// <summary>
    /// The visible topics of a visible chapter in display order, each with its visible subtopics (at most 100);
    /// <c>404</c> when the chapter is not visible.
    /// </summary>
    [HttpGet("chapters/{chapterId:guid}/topics")]
    [ProducesResponseType<PagedResponse<StudentTopicResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<StudentTopicResponse>>> ListTopics(
        Guid chapterId,
        [FromQuery] AcademicPageRequest request,
        [FromServices] ListMyTopicsHandler handler,
        CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(chapterId, request, cancellationToken));

    private ActionResult<T> Answer<T>(Result<T> result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
