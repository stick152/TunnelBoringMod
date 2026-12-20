using TunnelBoringMod;
using Xunit;

public class GlideStatsTests
{
    [Fact]
    public void SteadyGlideGivesTheRatio()
    {
        var s = new GlideStats();
        for (var i = 0; i < 100; i++)
        {
            s.Add(0.1f, 10f, 2.5f);
        }

        Assert.Equal(10f, s.MeanSpeed, 3);
        Assert.Equal(2.5f, s.MeanSink, 3);
        Assert.Equal(4f, s.Ratio, 3);
        Assert.Equal(10f, s.Seconds, 3);
    }

    [Fact]
    public void NothingRecordedGivesZeros()
    {
        var s = new GlideStats();
        Assert.Equal(0f, s.Ratio);
        Assert.Equal(0f, s.MeanSpeed);
        s.Add(0f, 9f, 1f);
        Assert.Equal(0f, s.Seconds);
    }

    [Fact]
    public void WeightsByTimeNotBySample()
    {
        var s = new GlideStats();
        s.Add(3f, 12f, 3f);
        s.Add(1f, 8f, 1f);
        Assert.Equal(11f, s.MeanSpeed, 3);
        Assert.Equal(2.5f, s.MeanSink, 3);
    }
}
