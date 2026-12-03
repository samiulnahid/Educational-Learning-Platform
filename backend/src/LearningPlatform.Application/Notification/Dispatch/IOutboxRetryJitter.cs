namespace LearningPlatform.Application.Notification.Dispatch;

/// <summary>
/// The random source of the retry jitter (G1 S3): uniform values in <c>[0, 1)</c>. Not a security value, so a
/// non-cryptographic generator is enough; tests inject fixed values.
/// </summary>
public interface IOutboxRetryJitter
{
    double NextUnitInterval();
}
