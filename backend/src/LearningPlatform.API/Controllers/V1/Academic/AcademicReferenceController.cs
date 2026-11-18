using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Academic.Subjects;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Contracts.Common;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Academic;

/// <summary>
/// Academic reference data for administration (L1.2a): the curriculum editions and the fixed classes 5–12. Both are
/// written only by migrations. Requires <c>academic.manage</c>; classes are limited to the caller's class scope.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/academic")]
public sealed class AcademicReferenceController : ApiControllerBase
{
    /// <summary>The curriculum editions (one provisional NCTB Bangla Version edition in L1), ordered by code.</summary>
    [HttpGet("editions")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<PagedResponse<CurriculumEditionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResponse<CurriculumEditionResponse>>> ListEditions(
        [FromQuery] AcademicPageRequest request,
        [FromServices] ListEditionsHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await handler.HandleAsync(request, cancellationToken));
    }

    /// <summary>The classes in grade order with their non-deleted subjects by status (optionally of one edition).</summary>
    [HttpGet("classes")]
    [RequirePermission(Permissions.AcademicManage)]
    [ProducesResponseType<PagedResponse<ClassSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResponse<ClassSummaryResponse>>> ListClasses(
        [FromQuery] ClassListRequest request,
        [FromServices] ListClassesHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await handler.HandleAsync(request, cancellationToken));
    }
}
