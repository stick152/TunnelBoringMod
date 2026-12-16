using TunnelBoringMod;
using Xunit;

public class SurveySpecTests
{
    [Fact]
    public void RunwayNeedsOnlyTheBasicReading()
    {
        var items = SurveySpec.For(ChainLeg.Runway, 1.0, 0.0);
        Assert.True(SurveySpec.Ready(items));
        Assert.False(items[1].Met);
        Assert.False(items[1].Required);
    }

    [Fact]
    public void ATunnelHalfReadIsNotReady()
    {
        Assert.False(SurveySpec.Ready(SurveySpec.For(ChainLeg.Tunnel, 0.5, 1.0)));
        Assert.True(SurveySpec.Ready(SurveySpec.For(ChainLeg.Tunnel, 1.0, 0.0)));
    }

    [Fact]
    public void RoadWantsHeights()
    {
        var items = SurveySpec.For(ChainLeg.Road, 0.0, 0.0);
        Assert.Contains("heights", items[0].Label);
        Assert.False(SurveySpec.Ready(items));
    }

    [Fact]
    public void BarFillsByFraction()
    {
        Assert.Equal("#####-----", SurveySpec.Bar(0.5, 10));
        Assert.Equal("#---------", SurveySpec.Bar(0.01, 10));
        Assert.Equal("----------", SurveySpec.Bar(0, 10));
        Assert.Equal("##########", SurveySpec.Bar(1, 10));
    }

    [Fact]
    public void ASiteNeedsTheDeepReading()
    {
        Assert.False(SurveySpec.Ready(SurveySpec.For("site", 1.0, 0.0)));
        Assert.True(SurveySpec.Ready(SurveySpec.For("site", 0.0, 1.0)));
    }
}
