using LearningPlatform.Application.Notification.Dispatch;

namespace LearningPlatform.UnitTests.Application.Notification;

/// <summary>
/// G1 S3 (G1-4): the full-jitter backoff. The delay is uniform in [0, ceiling) with ceiling = min(max, base × 2^(n − 1)),
/// computed without overflow, never negative and never reaching the ceiling.
/// </summary>
public sealed class OutboxRetryBackoffTests
{
    private static readonly TimeSpan Base = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Max = TimeSpan.FromHours(1);

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    [InlineData(4, 8)]
    [InlineData(5, 16)]
    [InlineData(6, 32)]
    [InlineData(7, 60)] // 64 min, capped at 1 h
    [InlineData(8, 60)]
    public void TheCeiling_DoublesFromTheBase_UpToTheCap(int attempt, int expectedMinutes) =>
        Assert.Equal(TimeSpan.FromMinutes(expectedMinutes), OutboxRetryBackoff.Ceiling(attempt, Base, Max));

    [Theory]
    [InlineData(63)]
    [InlineData(64)]
    [InlineData(1_000)]
    [InlineData(int.MaxValue)]
    public void AHugeAttemptNumber_NeverOverflows_AndStaysAtTheCap(int attempt) =>
        Assert.Equal(Max, OutboxRetryBackoff.Ceiling(attempt, Base, Max));

    [Fact]
    public void ALargeBase_NeverOverflows()
    {
        var hugeBase = TimeSpan.FromTicks(long.MaxValue / 3);

        Assert.Equal(TimeSpan.FromTicks(long.MaxValue / 3), OutboxRetryBackoff.Ceiling(1, hugeBase, TimeSpan.MaxValue));
        Assert.Equal(TimeSpan.MaxValue, OutboxRetryBackoff.Ceiling(3, hugeBase, TimeSpan.MaxValue));
    }

    [Fact]
    public void ABaseEqualToTheCap_AlwaysGivesTheCap()
    {
        for (var attempt = 1; attempt <= 8; attempt++)
        {
            Assert.Equal(Max, OutboxRetryBackoff.Ceiling(attempt, Max, Max));
        }
    }

    [Theory]
    [InlineData(0.0, 0)]
    [InlineData(0.25, 15)]
    [InlineData(0.5, 30)]
    public void TheDelay_IsTheJitterTimesTheCeiling(double unit, int expectedSeconds) =>
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), OutboxRetryBackoff.Delay(1, Base, Max, unit));

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    [InlineData(double.PositiveInfinity)]
    public void AJitterAtOrAboveOne_StaysBelowTheCeiling(double unit)
    {
        var delay = OutboxRetryBackoff.Delay(8, Base, Max, unit);

        Assert.True(delay < Max);
        Assert.True(delay > Max - TimeSpan.FromMilliseconds(1));
    }

    [Theory]
    [InlineData(-0.5)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.NaN)]
    public void ANegativeOrMissingJitter_GivesNoDelay_NeverANegativeOne(double unit) =>
        Assert.Equal(TimeSpan.Zero, OutboxRetryBackoff.Delay(3, Base, Max, unit));

    [Fact]
    public void JustBelowOne_NeverReachesTheCeiling_EvenWhenRoundingWould()
    {
        for (var attempt = 1; attempt <= 8; attempt++)
        {
            var ceiling = OutboxRetryBackoff.Ceiling(attempt, Base, Max);
            Assert.True(OutboxRetryBackoff.Delay(attempt, Base, Max, Math.BitDecrement(1.0)) < ceiling);
        }
    }

    /// <summary>Many seeded samples: every delay lies in [0, ceiling), and they cover the range (mean near half).</summary>
    [Fact]
    public void SeededSamples_StayInRange_AndSpreadAcrossIt()
    {
        var random = new Random(20261203);
        for (var attempt = 1; attempt <= 8; attempt++)
        {
            var ceiling = OutboxRetryBackoff.Ceiling(attempt, Base, Max);
            var samples = Enumerable.Range(0, 5_000).Select(_ => OutboxRetryBackoff.Delay(attempt, Base, Max, random.NextDouble())).ToList();

            Assert.All(samples, delay => Assert.InRange(delay, TimeSpan.Zero, ceiling - TimeSpan.FromTicks(1)));
            var meanShare = samples.Average(delay => delay.Ticks) / ceiling.Ticks;
            Assert.InRange(meanShare, 0.45, 0.55);
            Assert.True(samples.Min() < ceiling * 0.05 && samples.Max() > ceiling * 0.95);
        }
    }

    [Fact]
    public void InvalidArguments_AreRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => OutboxRetryBackoff.Ceiling(0, Base, Max));
        Assert.Throws<ArgumentOutOfRangeException>(() => OutboxRetryBackoff.Ceiling(1, TimeSpan.Zero, Max));
        Assert.Throws<ArgumentOutOfRangeException>(() => OutboxRetryBackoff.Ceiling(1, Max, Base));
    }
}
