using LearningPlatform.Application.Audit.AuditLogs;
using LearningPlatform.Contracts.Audit;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Auditing;

/// <summary>
/// <see cref="IAuditLogReadQueries"/> (S2.3) with no-tracking EF Core queries. The list is projected to the summary
/// fields, so the IP address, user agent, correlation id, changes and metadata are never even read for it.
/// <para>
/// Keyset paging in the order <c>occurred_at DESC, id DESC</c>: the next page is the row-value comparison
/// <c>(occurred_at, id) &lt; (cursor)</c>, plus the redundant bound <c>occurred_at &lt;= cursor</c> so PostgreSQL can
/// range-scan <c>ix_audit_logs_occurred_at</c> (and the action, actor and entity indexes when those filters apply).
/// Rows that exist when paging starts are not skipped or repeated. Rows committed later with newer timestamps appear
/// before the first page; a row committed late with an older timestamp may not appear in a paging session that has
/// already passed its position.
/// </para>
/// </summary>
internal sealed class AuditLogReadQueries(AppDbContext db) : IAuditLogReadQueries
{
    public async Task<IReadOnlyList<AuditLogSummaryResponse>> ListAsync(AuditLogQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var logs = db.Set<AuditLog>().AsNoTracking();
        var filter = query.Filter;

        if (filter.Action is { } action)
        {
            logs = logs.Where(log => log.Action == action);
        }

        if (filter.Outcome is { } outcome)
        {
            logs = logs.Where(log => log.Outcome == outcome);
        }

        if (filter.ActorUserId is { } actor)
        {
            logs = logs.Where(log => log.ActorUserId == actor);
        }

        if (filter.EntityType is { } entityType)
        {
            logs = logs.Where(log => log.EntityType == entityType);
        }

        if (filter.EntityId is { } entityId)
        {
            logs = logs.Where(log => log.EntityId == entityId);
        }

        if (filter.From is { } from)
        {
            logs = logs.Where(log => log.OccurredAt >= from);
        }

        if (filter.To is { } to)
        {
            logs = logs.Where(log => log.OccurredAt <= to);
        }

        if (query.After is { } after)
        {
            var occurredAt = after.OccurredAt;
            var id = after.Id;
            logs = logs.Where(log =>
                log.OccurredAt <= occurredAt
                && EF.Functions.LessThan(ValueTuple.Create(log.OccurredAt, log.Id), ValueTuple.Create(occurredAt, id)));
        }

        var rows = await logs
            .OrderByDescending(log => log.OccurredAt)
            .ThenByDescending(log => log.Id)
            .Take(query.Take)
            .Select(log => new
            {
                log.Id,
                log.OccurredAt,
                log.Action,
                log.Outcome,
                log.ActorUserId,
                log.ActorRole,
                log.EntityType,
                log.EntityId,
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new AuditLogSummaryResponse(
                row.Id, row.OccurredAt, row.Action, row.Outcome.ToString(), row.ActorUserId, row.ActorRole, row.EntityType, row.EntityId))
            .ToArray();
    }

    public Task<AuditLogDetailRow?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Set<AuditLog>()
            .AsNoTracking()
            .Where(log => log.Id == id)
            .Select(log => new AuditLogDetailRow(
                log.Id,
                log.OccurredAt,
                log.Action,
                log.Outcome,
                log.ActorUserId,
                log.ActorRole,
                log.EntityType,
                log.EntityId,
                log.IpAddress,
                log.UserAgent,
                log.CorrelationId,
                log.Changes,
                log.Metadata))
            .SingleOrDefaultAsync(cancellationToken);
}
