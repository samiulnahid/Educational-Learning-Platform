namespace LearningPlatform.Application.Subscription;

/// <summary>
/// The subscription entitlement check (BV-4, roadmap P3; the second of the two independent checks for premium content,
/// next to approved class access). Owned by the future Subscription module (milestone D). Until it exists, the only
/// implementation grants nothing (fail closed): premium content stays locked and only free previews are readable.
/// </summary>
public interface ISubscriptionEntitlements
{
    /// <summary>
    /// Whether <paramref name="studentId"/> (always the session's user) holds an active, valid entitlement covering the
    /// class's premium content now. Expired, refunded, revoked or invalid entitlements grant nothing.
    /// </summary>
    Task<bool> HasActiveEntitlementAsync(Guid studentId, Guid classId, CancellationToken cancellationToken = default);
}
