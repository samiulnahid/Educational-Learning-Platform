using LearningPlatform.Application.Notification.Dispatch;

namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>
/// Test-only <see cref="IOutboxRetryJitter"/> (G1 S3): returns <see cref="Value"/>, so every jittered retry delay is exact
/// (<c>ceiling × Value</c>). Never registered outside the test hosts.
/// </summary>
public sealed class FixedRetryJitter : IOutboxRetryJitter
{
    public const double DefaultValue = 0.5;

    public double Value { get; set; } = DefaultValue;

    public double NextUnitInterval() => Value;
}
