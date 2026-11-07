namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>
/// The real clock plus an adjustable offset, so tests can move time forward; or, once frozen, an exact
/// instant (for boundary tests such as the refresh-token grace period).
/// </summary>
public sealed class TestTimeProvider : TimeProvider
{
    private long _offsetTicks;
    private long _frozenUtcTicks; // 0 = not frozen

    public override DateTimeOffset GetUtcNow()
    {
        var frozen = Interlocked.Read(ref _frozenUtcTicks);
        return frozen != 0
            ? new DateTimeOffset(frozen, TimeSpan.Zero)
            : base.GetUtcNow().AddTicks(Interlocked.Read(ref _offsetTicks));
    }

    public void Advance(TimeSpan by)
    {
        if (Interlocked.Read(ref _frozenUtcTicks) != 0)
        {
            Interlocked.Add(ref _frozenUtcTicks, by.Ticks);
        }
        else
        {
            Interlocked.Add(ref _offsetTicks, by.Ticks);
        }
    }

    /// <summary>Stops the clock at <paramref name="instant"/> (UTC) until <see cref="Reset"/>.</summary>
    public void FreezeAt(DateTimeOffset instant) => Interlocked.Exchange(ref _frozenUtcTicks, instant.UtcTicks);

    /// <summary>The current time in whole seconds (stored exactly by PostgreSQL), for <see cref="FreezeAt"/>.</summary>
    public static DateTimeOffset WholeSecondNow() => DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());

    public void Reset()
    {
        Interlocked.Exchange(ref _offsetTicks, 0);
        Interlocked.Exchange(ref _frozenUtcTicks, 0);
    }
}
