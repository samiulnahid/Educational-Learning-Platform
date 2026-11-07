using System.Text.RegularExpressions;
using LearningPlatform.Domain.Audit;

namespace LearningPlatform.Application.Common.Auditing;

/// <summary>
/// An audit event to record (security-zone §9). The actor, time, IP address, user agent and
/// correlation id are added by <see cref="IAuditLog"/>. <see cref="Changes"/> and
/// <see cref="Metadata"/> are redacted before they are stored, but callers still never put raw
/// credentials, tokens or request bodies into them.
/// </summary>
/// <param name="Action">Stable, lower-case dotted name, e.g. <c>identity.superadmin_bootstrapped</c>.</param>
public sealed partial record AuditEvent(string Action, AuditOutcome Outcome)
{
    public string? EntityType { get; init; }

    public string? EntityId { get; init; }

    /// <summary>Changed values (redacted before storage).</summary>
    public IReadOnlyDictionary<string, object?>? Changes { get; init; }

    /// <summary>Extra context such as a failure reason (redacted before storage).</summary>
    public IReadOnlyDictionary<string, object?>? Metadata { get; init; }

    /// <summary>Overrides the actor taken from the current user (e.g. a system action).</summary>
    public Guid? ActorUserId { get; init; }

    public string? ActorRole { get; init; }

    /// <summary>Whether an action name has the required form (<c>module.something</c>, lower case).</summary>
    public static bool IsValidAction(string? action) =>
        action is { Length: > 0 and <= AuditLog.ActionMaxLength } && ActionPattern().IsMatch(action);

    [GeneratedRegex("^[a-z][a-z0-9_]*(\\.[a-z0-9_]+)+$")]
    private static partial Regex ActionPattern();
}
