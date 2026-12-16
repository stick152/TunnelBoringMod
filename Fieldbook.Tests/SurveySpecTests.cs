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

    [Fact]
    public void ABaseSiteNeedsOnlyTheGround()
    {
        Assert.True(SurveySpec.Ready(SurveySpec.For("site", 1.0, 0.0, "base")));
        Assert.False(SurveySpec.Ready(SurveySpec.For("site", 1.0, 0.0, "well survey")));
        Assert.False(SurveySpec.Ready(SurveySpec.For("site", 0.5, 0.0, "base")));
    }

    [Fact]
    public void PurposesStepThroughTheListAndBackToNone()
    {
        var p = "";
        var seen = new System.Collections.Generic.List<string>();
        for (var i = 0; i < SitePurposes.All.Length; i++)
        {
            p = SitePurposes.Next(p);
            seen.Add(p);
        }

        Assert.Equal(SitePurposes.All, seen.ToArray());
        Assert.Equal("", SitePurposes.Next(p));
        Assert.Equal("well survey", SitePurposes.Next("something typed at the console"));
    }
}
