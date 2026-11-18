using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Academic.Subjects;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Contracts.Common;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Academic;

/// <summary>
/// Subject administration (L1.2a; L1-B §6, §7, §9). Every endpoint requires <c>academic.manage</c>; publishing and
/// unpublishing also <c>academic.publish</c>, and archiving a Published subject checks it in the handler. Subjects
/// outside the caller's class scope are answered as not found. Writes need a frontend Origin and a CSRF token, take
/// the current <c>version</c> (409 <c>academic.node.version_conflict</c> when stale) and are audited in the same
/// transaction. Nothing is ever hard-deleted; nothing is cached.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/academic")]
public sealed class SubjectsController : ApiControllerBase
{
    /// <summary>A class's subjects in display order (filters: edition, status, group, missing language).</summary>
    [HttpGet("classes/{classId:guid}/subjects")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<PagedResponse<AcademicNodeSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<AcademicNodeSummaryResponse>>> List(
        Guid classId,
        [FromQuery] SubjectListRequest request,
        [FromServices] ListSubjectsHandler handler,
        CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(classId, request, cancellationToken));

    /// <summary>
    /// Creates a Draft subject at the end of the class's list. <c>404</c> unknown class or edition; <c>409</c> code
    /// taken; <c>422</c> retired edition, groups below Class 9, or 100 subjects already.
    /// </summary>
    [HttpPost("classes/{classId:guid}/subjects")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> Create(
        Guid classId,
        CreateSubjectRequest request,
        [FromServices] CreateSubjectHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.HandleAsync(classId, request, cancellationToken);
        return result.IsFailure
            ? LocalizedProblem(result.Error!)
            : CreatedAtAction(nameof(Get), new { id = result.Value.Node.Id, version = "1" }, result.Value);
    }

    /// <summary>Rewrites the order of the class's subjects of one edition; the answer is the new list.</summary>
    [HttpPut("classes/{classId:guid}/subjects/order")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<PagedResponse<AcademicNodeSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<PagedResponse<AcademicNodeSummaryResponse>>> Reorder(
        Guid classId,
        ReorderSubjectsRequest request,
        [FromServices] ReorderSubjectsHandler handler,
        CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(classId, request, cancellationToken));

    /// <summary>One subject with its translations.</summary>
    [HttpGet("subjects/{id:guid}")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> Get(
        Guid id, [FromServices] GetSubjectHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(id, cancellationToken));

    /// <summary>Changes the code and the groups (never the class or the edition).</summary>
    [HttpPut("subjects/{id:guid}")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> Update(
        Guid id, UpdateSubjectRequest request, [FromServices] UpdateSubjectHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(id, request, cancellationToken));

    /// <summary>Adds (no version) or replaces (its version) the translation of one enabled language.</summary>
    [HttpPut("subjects/{id:guid}/translations/{languageCode}")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> SaveTranslation(
        Guid id, [FromRoute] AcademicLanguageRoute route, SaveAcademicTranslationRequest request,
        [FromServices] SaveSubjectTranslationHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(id, route.LanguageCode, request, cancellationToken));

    /// <summary>Removes one translation (its version in the query); a required one of a Published subject cannot be removed.</summary>
    [HttpDelete("subjects/{id:guid}/translations/{languageCode}")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> RemoveTranslation(
        Guid id, [FromRoute] AcademicLanguageRoute route, [FromQuery] AcademicVersionQuery query,
        [FromServices] RemoveSubjectTranslationHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.HandleAsync(id, route.LanguageCode, query, cancellationToken));

    /// <summary>Draft → Published. Requires <c>academic.manage</c> and <c>academic.publish</c>.</summary>
    [HttpPost("subjects/{id:guid}/publish")]
    [RequirePermission(Permissions.AcademicManage)]
    [RequirePermission(Permissions.AcademicPublish)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> Publish(
        Guid id, AcademicVersionRequest request, [FromServices] SubjectLifecycleHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.PublishAsync(id, request, cancellationToken));

    /// <summary>Published → Draft. Requires <c>academic.manage</c> and <c>academic.publish</c>.</summary>
    [HttpPost("subjects/{id:guid}/unpublish")]
    [RequirePermission(Permissions.AcademicManage)]
    [RequirePermission(Permissions.AcademicPublish)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> Unpublish(
        Guid id, AcademicVersionRequest request, [FromServices] SubjectLifecycleHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.UnpublishAsync(id, request, cancellationToken));

    /// <summary>Draft or Published → Archived (a Published subject also needs <c>academic.publish</c>, else 403).</summary>
    [HttpPost("subjects/{id:guid}/archive")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> Archive(
        Guid id, AcademicVersionRequest request, [FromServices] SubjectLifecycleHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.ArchiveAsync(id, request, cancellationToken));

    /// <summary>Archived → Draft.</summary>
    [HttpPost("subjects/{id:guid}/restore")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<AcademicNodeDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<AcademicNodeDetailResponse>> Restore(
        Guid id, AcademicVersionRequest request, [FromServices] SubjectLifecycleHandler handler, CancellationToken cancellationToken) =>
        Answer(await handler.RestoreAsync(id, request, cancellationToken));

    /// <summary>Soft-deletes a never-published Draft without chapters (<c>204</c>); never a hard delete.</summary>
    [HttpDelete("subjects/{id:guid}")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Delete(
        Guid id, [FromQuery] AcademicVersionQuery query, [FromServices] SubjectLifecycleHandler handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.DeleteAsync(id, query, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : NoContent();
    }

    private ActionResult<T> Answer<T>(Result<T> result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
