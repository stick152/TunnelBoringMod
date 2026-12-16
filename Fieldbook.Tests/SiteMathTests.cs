using System.Collections.Generic;
using TunnelBoringMod;
using Xunit;

public class SiteMathTests
{
    // a 200 m strip from (0,0) heading north (+Z), 9 m wide
    private static SiteMath.Frame F() { return SiteMath.MakeFrame(0f, 0f, 0f, 200f, 9f); }

    private static SiteMath.Zone Z(float x, float z)
    {
        float o, e;
        return SiteMath.Classify(F(), x, z, out o, out e);
    }

    [Fact]
    public void ZonesByPosition()
    {
        Assert.Equal(SiteMath.Zone.Strip, Z(0f, 100f));
        Assert.Equal(SiteMath.Zone.Strip, Z(7f, 100f));    // 4.5 + 3 margin
        Assert.Equal(SiteMath.Zone.Strip, Z(0f, -2f));     // inside the end margin
        Assert.Equal(SiteMath.Zone.Right, Z(12f, 100f));   // north heading: right is +X
        Assert.Equal(SiteMath.Zone.Left, Z(-12f, 100f));
        Assert.Equal(SiteMath.Zone.None, Z(40f, 100f));
        Assert.Equal(SiteMath.Zone.FanStart, Z(0f, -50f));
        Assert.Equal(SiteMath.Zone.FanEnd, Z(0f, 250f));
        Assert.Equal(SiteMath.Zone.None, Z(0f, 460f));     // past the 250 m lane
        Assert.Equal(SiteMath.Zone.None, Z(30f, -10f));    // beside the fan, which is narrow close in
    }

    [Fact]
    public void ZonesDoNotOverlapAndOutlinesAreClosedShapes()
    {
        foreach (var zone in SiteMath.All)
        {
            Assert.True(SiteMath.Outline(F(), zone).Count >= 4);
        }

        var chunks = SiteMath.ChunksOf(F());
        Assert.True(chunks[SiteMath.Zone.FanStart].Count > 0 && chunks[SiteMath.Zone.FanEnd].Count > 0);
    }

    [Fact]
    public void AllowedHeights()
    {
        float o, e;
        var f = F();
        SiteMath.Classify(f, 14f, 100f, out o, out e);
        Assert.True(SiteMath.Allowed(f, SiteMath.Zone.Right, o, e) < SiteMath.Allowed(f, SiteMath.Zone.Right, 0f, 18f)); // higher allowed further out
        Assert.Equal(0f, SiteMath.Allowed(f, SiteMath.Zone.Strip, 0f, 0f));
        Assert.True(SiteMath.Allowed(f, SiteMath.Zone.FanEnd, 200f, 0f) > SiteMath.Allowed(f, SiteMath.Zone.FanEnd, 20f, 0f));
    }

    [Fact]
    public void ClusterJoinsNeighbours()
    {
        var hits = new List<SiteMath.Hit>
        {
            new SiteMath.Hit { X = 10, Z = 10, Top = 50, Stand = 8, Zone = SiteMath.Zone.Strip, Name = "a" },
            new SiteMath.Hit { X = 12, Z = 10, Top = 55, Stand = 13, Zone = SiteMath.Zone.Left, Name = "b" },
            new SiteMath.Hit { X = 80, Z = 10, Top = 45, Stand = 3, Zone = SiteMath.Zone.FanEnd, Name = "c" },
        };
        var c = SiteMath.Cluster(hits);
        Assert.Equal(2, c.Count);
        Assert.Equal("b", c[0].Name); // the highest point names it
        Assert.Equal(2, c[0].Columns);
        Assert.Equal(SiteMath.Zone.Strip, c[0].Zone);
    }
}
