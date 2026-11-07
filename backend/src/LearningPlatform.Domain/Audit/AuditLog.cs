using LearningPlatform.Domain.Common;

namespace LearningPlatform.Domain.Audit;

/// <summary>
/// One audit event (security-zone §9). Append-only: a database trigger rejects updates and deletes.
/// Written in the same transaction as the change it describes; <see cref="Changes"/> and
/// <see cref="Metadata"/> are JSON documents that are redacted before they are stored.
/// </summary>
public sealed class AuditLog : Entity
{
    public const int ActionMaxLength = 100;
    public const int ActorRoleMaxLength = 50;
    public const int EntityTypeMaxLength = 100;
    public const int EntityIdMaxLength = 100;
    public const int IpAddressMaxLength = 45;
    public const int UserAgentMaxLength = 512;
    public const int CorrelationIdMaxLength = 64;

    private AuditLog()
    {
    }

    public AuditLog(
        DateTimeOffset occurredAt,
        string action,
        AuditOutcome outcome,
        Guid? actorUserId = null,
        string? actorRole = null,
        string? entityType = null,
        string? entityId = null,
        string? ipAddress = null,
        string? userAgent = null,
        string? correlationId = null,
        string? changesJson = null,
        string? metadataJson = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        if (action.Length > ActionMaxLength)
        {
            throw new ArgumentException($"An audit action is at most {ActionMaxLength} characters.", nameof(action));
        }

        OccurredAt = occurredAt;
        Action = action;
        Outcome = outcome;
        ActorUserId = actorUserId;
        ActorRole = actorRole;
        EntityType = entityType;
        EntityId = entityId;
        IpAddress = ipAddress;
        UserAgent = userAgent is { Length: > UserAgentMaxLength } ? userAgent[..UserAgentMaxLength] : userAgent;
        CorrelationId = correlationId;
        Changes = changesJson;
        Metadata = metadataJson;
    }

    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>Who acted; <c>null</c> for anonymous or system actions.</summary>
    public Guid? ActorUserId { get; private set; }

    public string? ActorRole { get; private set; }

    /// <summary>Stable action name, e.g. <c>auth.sign_in</c>.</summary>
    public string Action { get; private set; } = null!;

    public string? EntityType { get; private set; }

    public string? EntityId { get; private set; }

    public AuditOutcome Outcome { get; private set; }

    public string? IpAddress { get; private set; }

    public string? UserAgent { get; private set; }

    public string? CorrelationId { get; private set; }

    /// <summary>Redacted JSON document of the changed values.</summary>
    public string? Changes { get; private set; }

    /// <summary>Redacted JSON document with extra context.</summary>
    public string? Metadata { get; private set; }
}
