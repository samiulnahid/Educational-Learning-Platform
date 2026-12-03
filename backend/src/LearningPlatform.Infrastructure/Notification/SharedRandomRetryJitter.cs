using LearningPlatform.Application.Notification.Dispatch;

namespace LearningPlatform.Infrastructure.Notification;

/// <summary>The retry jitter from <see cref="Random.Shared"/> (thread-safe; jitter is not a security value).</summary>
internal sealed class SharedRandomRetryJitter : IOutboxRetryJitter
{
    public double NextUnitInterval() => Random.Shared.NextDouble();
}
