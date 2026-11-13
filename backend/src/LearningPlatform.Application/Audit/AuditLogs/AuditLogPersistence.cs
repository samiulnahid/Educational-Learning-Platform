using LearningPlatform.Contracts.Audit;
using LearningPlatform.Domain.Audit;

namespace LearningPlatform.Application.Audit.AuditLogs;

/// <summary>
/// Read-only audit queries (S2.3, decision I3). Implemented in Infrastructure with no-tracking EF Core projections.
/// The list never reads the IP address, user agent, correlation id, changes or metadata.
/// </summary>
public interface IAuditLogReadQueries
{
    /// <summary>At most <see cref="AuditLogQuery.Take"/> events matching the filter, newest first, after the position.</summary>
    Task<IReadOnlyList<AuditLogSummaryResponse>> ListAsync(AuditLogQuery query, CancellationToken cancellationToken = default);

    /// <summary>One event with every field as stored, or <c>null</c>.</summary>
    Task<AuditLogDetailRow?> GetAsync(Guid id, CancellationToken cancellationToken = default);
}

/// <summary>Validated list filters. Text filters are exact; the time range is inclusive (UTC).</summary>
public sealed record AuditLogFilter(
    string? Action,
    AuditOutcome? Outcome,
    Guid? ActorUserId,
    string? EntityType,
    string? EntityId,
    DateTimeOffset? From,
    DateTimeOffset? To);

/// <summary>A position in the order <c>occurred_at DESC, id DESC</c>: the last event of the previous page.</summary>
public sealed record AuditLogPosition(DateTimeOffset OccurredAt, Guid Id);

/// <param name="After">Only events strictly after this position in the order (the next page), or from the start.</param>
/// <param name="Take">How many events to read (the page size plus one, to know whether another page exists).</param>
public sealed record AuditLogQuery(AuditLogFilter Filter, AuditLogPosition? After, int Take);

/// <summary>An event as stored; <see cref="Changes"/> and <see cref="Metadata"/> are raw JSON text.</summary>
public sealed record AuditLogDetailRow(
    Guid Id,
    DateTimeOffset OccurredAt,
    string Action,
    AuditOutcome Outcome,
    Guid? ActorUserId,
    string? ActorRole,
    string? EntityType,
    string? EntityId,
    string? IpAddress,
    string? UserAgent,
    string? CorrelationId,
    string? Changes,
    string? Metadata);

/// <summary>
/// Integrity protection of audit cursors (S2.3, owner requirement). Implemented in Infrastructure with ASP.NET Core
/// Data Protection (authenticated encryption, managed and rotated keys; no extra secret). A cursor that was changed
/// in any way cannot be unprotected.
/// </summary>
public interface IAuditCursorProtector
{
    string Protect(string payload);

    /// <summary><c>false</c> for anything that was not produced by <see cref="Protect"/> unchanged.</summary>
    bool TryUnprotect(string cursor, out string payload);
}
