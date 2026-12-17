using TunnelBoringMod;
using Xunit;

public class SitePurposesTests
{
    [Fact]
    public void AnAirportPurposeKeepsItsStripSize()
    {
        var p = SitePurposes.WithSize(199.4, 9);
        Assert.Equal("airport 199x9", p);
        Assert.True(SitePurposes.IsAirport(p));
        double l, w;
        SitePurposes.Size(p, out l, out w);
        Assert.Equal(199, l);
        Assert.Equal(9, w);
    }

    [Fact]
    public void AnAirportWithoutASizeAsksForTheDefault()
    {
        double l, w;
        SitePurposes.Size("airport", out l, out w);
        Assert.Equal(SitePurposes.DefaultStripLength, l);
        Assert.Equal(SitePurposes.DefaultStripWidth, w);
        SitePurposes.Size("airport 5x9", out l, out w); // too short to be a strip: the default
        Assert.Equal(SitePurposes.DefaultStripLength, l);
    }

    [Fact]
    public void ASizedAirportStepsOnToTheNextPurposeAndOnlyNeedsTheGround()
    {
        Assert.Equal("", SitePurposes.Next("airport 199x9"));
        Assert.False(SitePurposes.NeedsDeep("airport 199x9"));
        Assert.True(SitePurposes.NeedsDeep("mine"));
        Assert.Equal("airport", SitePurposes.Next("trader"));
    }
}
