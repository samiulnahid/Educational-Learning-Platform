using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Infrastructure.Persistence;

namespace LearningPlatform.Infrastructure.Auditing;

/// <summary>
/// <see cref="IAuditLog"/> over <see cref="AppDbContext"/>: adds an <see cref="AuditLog"/> row to the
/// current unit of work, never saves it alone, and never modifies an existing row. The time comes
/// from <see cref="TimeProvider"/>, the actor from <see cref="ICurrentUser"/> (unless the event
/// overrides it), the IP address, user agent and correlation id from <see cref="IRequestContext"/>;
/// the trace id is added to the metadata (the table has no column for it). Changes and metadata
/// are redacted by <see cref="AuditRedactor"/> before they are stored.
/// </summary>
internal sealed class EfAuditLog(
    AppDbContext db,
    TimeProvider timeProvider,
    ICurrentUser currentUser,
    IRequestContext requestContext) : IAuditLog
{
    public void Record(AuditEvent auditEvent)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);
        if (!AuditEvent.IsValidAction(auditEvent.Action))
        {
            throw new ArgumentException(
                $"Audit action '{auditEvent.Action}' must be a lower-case dotted name such as 'identity.superadmin_bootstrapped'.",
                nameof(auditEvent));
        }

        db.Set<AuditLog>().Add(new AuditLog(
            timeProvider.GetUtcNow(),
            auditEvent.Action,
            auditEvent.Outcome,
            auditEvent.ActorUserId ?? currentUser.UserId,
            auditEvent.ActorRole,
            Limit(auditEvent.EntityType, AuditLog.EntityTypeMaxLength),
            Limit(auditEvent.EntityId, AuditLog.EntityIdMaxLength),
            Limit(requestContext.IpAddress, AuditLog.IpAddressMaxLength),
            requestContext.UserAgent,
            Limit(requestContext.CorrelationId, AuditLog.CorrelationIdMaxLength),
            AuditRedactor.ToJson(auditEvent.Changes),
            AuditRedactor.ToJson(WithTraceId(auditEvent.Metadata, requestContext.TraceId))));
    }

    private static IReadOnlyDictionary<string, object?>? WithTraceId(IReadOnlyDictionary<string, object?>? metadata, string? traceId)
    {
        if (string.IsNullOrEmpty(traceId))
        {
            return metadata;
        }

        var combined = metadata is null ? new Dictionary<string, object?>() : new Dictionary<string, object?>(metadata);
        combined["traceId"] = traceId;
        return combined;
    }

    private static string? Limit(string? value, int maxLength) =>
        value is { Length: > 0 } && value.Length > maxLength ? value[..maxLength] : value;
}
