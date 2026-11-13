using System.Text.Json;

namespace LearningPlatform.Contracts.Audit;

/// <summary>
/// Query of <c>GET /api/v1/audit-logs</c> (SZ-07, S2.3). Every filter is optional; filters combine with AND.
/// Results are newest first (<c>occurred_at DESC, id DESC</c>) and paged with a cursor (the approved exception to
/// <c>PagedResponse</c>): pass the previous page's <see cref="AuditLogPageResponse.NextCursor"/> with the same
/// filters to read the next page.
/// </summary>
public sealed record AuditLogListRequest
{
    /// <summary>Items per page: 1–100 (default 20).</summary>
    public int PageSize { get; set; } = 20;

    /// <summary>The previous page's <c>nextCursor</c>; valid only with the same filters and for a limited time.</summary>
    public string? Cursor { get; set; }

    /// <summary>Exact action code, e.g. <c>identity.role_permissions_changed</c>.</summary>
    public string? Action { get; set; }

    /// <summary><c>Success</c> or <c>Failure</c>.</summary>
    public string? Outcome { get; set; }

    /// <summary>The acting user's id.</summary>
    public Guid? ActorUserId { get; set; }

    /// <summary>Exact entity type, e.g. <c>user</c> or <c>role</c>.</summary>
    public string? EntityType { get; set; }

    /// <summary>Exact entity id; requires <see cref="EntityType"/>.</summary>
    public string? EntityId { get; set; }

    /// <summary>Earliest time, inclusive (UTC, ISO 8601 with <c>Z</c>).</summary>
    public DateTimeOffset? From { get; set; }

    /// <summary>Latest time, inclusive (UTC, ISO 8601 with <c>Z</c>); not before <see cref="From"/>.</summary>
    public DateTimeOffset? To { get; set; }
}

/// <summary>
/// One audit event in the list: summary fields only. Never contains the IP address, user agent, correlation id,
/// changes or metadata (those are in <see cref="AuditLogDetailResponse"/>).
/// </summary>
/// <param name="Id">The event id.</param>
/// <param name="OccurredAt">When it happened (UTC).</param>
/// <param name="Action">Stable action code; the interface translates it.</param>
/// <param name="Outcome"><c>Success</c> or <c>Failure</c>.</param>
/// <param name="ActorUserId">The acting user's id, if any (system actions have none).</param>
/// <param name="ActorRole">The acting user's role at the time, if any.</param>
/// <param name="EntityType">The affected entity's type, if any.</param>
/// <param name="EntityId">The affected entity's id, if any.</param>
public sealed record AuditLogSummaryResponse(
    Guid Id,
    DateTimeOffset OccurredAt,
    string Action,
    string Outcome,
    Guid? ActorUserId,
    string? ActorRole,
    string? EntityType,
    string? EntityId);

/// <summary>
/// One audit event with every recorded field (<c>GET /api/v1/audit-logs/{id}</c>, SuperAdmin only).
/// <see cref="Changes"/> and <see cref="Metadata"/> are as stored (redacted when written), with email addresses
/// additionally masked (<c>a***@example.com</c>).
/// </summary>
/// <param name="Id">The event id.</param>
/// <param name="OccurredAt">When it happened (UTC).</param>
/// <param name="Action">Stable action code.</param>
/// <param name="Outcome"><c>Success</c> or <c>Failure</c>.</param>
/// <param name="ActorUserId">The acting user's id, if any.</param>
/// <param name="ActorRole">The acting user's role at the time, if any.</param>
/// <param name="EntityType">The affected entity's type, if any.</param>
/// <param name="EntityId">The affected entity's id, if any.</param>
/// <param name="IpAddress">The client IP address of the request, if recorded.</param>
/// <param name="UserAgent">The client user agent of the request, if recorded.</param>
/// <param name="CorrelationId">The request's correlation id, matching the API logs.</param>
/// <param name="Changes">Changed values (JSON), if any.</param>
/// <param name="Metadata">Extra context (JSON), if any.</param>
public sealed record AuditLogDetailResponse(
    Guid Id,
    DateTimeOffset OccurredAt,
    string Action,
    string Outcome,
    Guid? ActorUserId,
    string? ActorRole,
    string? EntityType,
    string? EntityId,
    string? IpAddress,
    string? UserAgent,
    string? CorrelationId,
    JsonElement? Changes,
    JsonElement? Metadata);

/// <summary>A page of audit events (the approved cursor-pagination exception: no page number or total count).</summary>
/// <param name="Items">At most <paramref name="PageSize"/> events, newest first.</param>
/// <param name="NextCursor">The cursor for the next page, or <c>null</c> on the last page.</param>
/// <param name="PageSize">The page size used.</param>
public sealed record AuditLogPageResponse(IReadOnlyList<AuditLogSummaryResponse> Items, string? NextCursor, int PageSize);
