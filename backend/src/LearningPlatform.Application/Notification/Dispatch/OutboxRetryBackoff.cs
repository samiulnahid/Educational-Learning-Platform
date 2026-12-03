namespace LearningPlatform.Application.Notification.Dispatch;

/// <summary>
/// The retry delay after a provider failure or timeout (G1 S3; G1-4: exponential backoff with full jitter). The delay is
/// uniform in <c>[0, ceiling)</c> with <c>ceiling = min(maximum, base × 2^(attempt − 1))</c>, computed in ticks without
/// overflow. The caller parks a retry that would fall at or after the message's expiry (D-S3-2).
/// </summary>
public static class OutboxRetryBackoff
{
    /// <summary>The ceiling of the delay after attempt <paramref name="attempt"/> (1 for the first attempt).</summary>
    public static TimeSpan Ceiling(int attempt, TimeSpan baseDelay, TimeSpan maxDelay)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attempt, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(baseDelay, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxDelay, baseDelay);

        // base × 2^exponent <= max exactly when base <= max >> exponent (both positive), so the shift never overflows.
        var exponent = Math.Min(attempt - 1, 62);
        var baseTicks = baseDelay.Ticks;
        var maxTicks = maxDelay.Ticks;
        return TimeSpan.FromTicks(baseTicks > maxTicks >> exponent ? maxTicks : baseTicks << exponent);
    }

    /// <summary>
    /// The full-jitter delay: <paramref name="unitInterval"/> (uniform in <c>[0, 1)</c>) times the ceiling, always in
    /// <c>[0, ceiling)</c>. A value outside <c>[0, 1)</c> (or NaN) from a faulty source is clamped into it.
    /// </summary>
    public static TimeSpan Delay(int attempt, TimeSpan baseDelay, TimeSpan maxDelay, double unitInterval)
    {
        var ceiling = Ceiling(attempt, baseDelay, maxDelay).Ticks;
        var unit = unitInterval >= 0 ? Math.Min(unitInterval, Math.BitDecrement(1.0)) : 0; // NaN fails ">= 0"
        var ticks = (long)(ceiling * unit);

        // Rounding of a large ceiling times a value just below 1 can reach the ceiling itself.
        return TimeSpan.FromTicks(Math.Min(ticks, ceiling - 1));
    }
}
