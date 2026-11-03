using LearningPlatform.Domain.Common;

namespace LearningPlatform.UnitTests.Domain.Common;

public sealed class SequentialGuidTests
{
    [Fact]
    public void NewGuid_SetsVersion7AndRfcVariant()
    {
        var id = SequentialGuid.NewGuid().ToString("N");

        Assert.Equal('7', id[12]);
        Assert.Contains(id[16], "89ab");
    }

    [Fact]
    public void NewGuid_EncodesTimestampInFirst48Bits()
    {
        var timestamp = DateTimeOffset.FromUnixTimeMilliseconds(1_762_160_000_123);

        var id = SequentialGuid.NewGuid(timestamp).ToString("N");

        var encodedMs = Convert.ToInt64(id[..12], 16);
        Assert.Equal(timestamp.ToUnixTimeMilliseconds(), encodedMs);
    }

    [Fact]
    public void NewGuid_LaterTimestamp_SortsAfterEarlierTimestamp()
    {
        var earlier = SequentialGuid.NewGuid(DateTimeOffset.FromUnixTimeMilliseconds(1_000_000));
        var later = SequentialGuid.NewGuid(DateTimeOffset.FromUnixTimeMilliseconds(1_000_001));

        Assert.True(string.CompareOrdinal(earlier.ToString("N"), later.ToString("N")) < 0);
    }

    [Fact]
    public void NewGuid_ProducesUniqueValues()
    {
        var ids = Enumerable.Range(0, 10_000).Select(_ => SequentialGuid.NewGuid()).ToHashSet();

        Assert.Equal(10_000, ids.Count);
    }
}
