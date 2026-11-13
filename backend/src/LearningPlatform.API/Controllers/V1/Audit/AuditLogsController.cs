using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Audit.AuditLogs;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Audit;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Audit;

/// <summary>
/// The audit-log viewer API (SZ-07, S2.3; security-zone §9). Read-only: the audit log is append-only and nothing
/// here changes it. Every endpoint requires <c>audit.read</c>, which only SuperAdmin holds and which cannot be
/// delegated (R1); the handlers check the role again. Reading is not itself audited in S2. No export.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/audit-logs")]
public sealed class AuditLogsController : ApiControllerBase
{
    /// <summary>
    /// Audit events, newest first (<c>occurred_at DESC, id DESC</c>), summary fields only (no IP address, user agent,
    /// correlation id, changes or metadata). Filters (exact, combined with AND): <c>action</c>, <c>outcome</c>,
    /// <c>actorUserId</c>, <c>entityType</c>, <c>entityId</c> (requires <c>entityType</c>), <c>from</c> and <c>to</c>
    /// (UTC, inclusive, <c>from ≤ to</c>). <c>pageSize</c> 1–100 (default 20). Cursor pagination (the approved
    /// exception to <c>PagedResponse</c>): pass <c>nextCursor</c> with the same filters for the next page; it is
    /// integrity-protected, bound to the filters and valid for 24 hours. <c>400 validation.failed</c> for invalid
    /// filters; <c>400 audit.cursor_invalid</c> for a malformed, changed, mismatched or expired cursor; <c>403</c>
    /// without <c>audit.read</c>.
    /// </summary>
    [HttpGet]
    [RequirePermission(Permissions.AuditRead)]
    [ProducesResponseType<AuditLogPageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AuditLogPageResponse>> ListAuditLogs(
        [FromQuery] AuditLogListRequest request,
        [FromServices] ListAuditLogsHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.HandleAsync(request, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }

    /// <summary>
    /// One audit event with every recorded field, including the IP address, user agent, correlation id, changes and
    /// metadata. Email addresses inside changes and metadata are masked (<c>a***@example.com</c>); the stored event
    /// is not changed. <c>404 audit.log.not_found</c> for an unknown id; <c>403</c> without <c>audit.read</c>.
    /// </summary>
    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.AuditRead)]
    [ProducesResponseType<AuditLogDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AuditLogDetailResponse>> GetAuditLog(
        Guid id,
        [FromServices] GetAuditLogHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.HandleAsync(id, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }
}
