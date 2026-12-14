using LearningPlatform.Application.Subscription;

namespace LearningPlatform.Infrastructure.Subscription;

/// <summary>
/// The entitlement check before the Subscription module (milestone D) exists: no subscriptions exist, so nobody holds
/// an entitlement (fail closed). Replaced by the real check with D; never by a configuration switch.
/// </summary>
internal sealed class NoSubscriptionEntitlements : ISubscriptionEntitlements
{
    public Task<bool> HasActiveEntitlementAsync(Guid studentId, Guid classId, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);
}
