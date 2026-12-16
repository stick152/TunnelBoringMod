using System;
using System.Collections.Generic;
using TunnelBoringMod;
using Xunit;

public class RoadFootprintTests
{
    [Fact]
    public void AStraightRoadCoversItsStripWithChainageAndOffset()
    {
        var line = new List<RoadPoint> { new RoadPoint(0, 0, 0), new RoadPoint(20, 0, 0) };
        var cols = RoadFootprint.Columns(line, 3);
        Assert.All(cols, c => Assert.True(c.Offset <= 3));
        var mid = cols.Find(c => c.X == 10 && c.Z == 1);
        Assert.Equal(10.5, mid.Chainage, 6);
        Assert.Equal(1.5, mid.Offset, 6);
        Assert.Equal(1, mid.Side);
        Assert.Equal(-1, cols.Find(c => c.X == 10 && c.Z == -2).Side);
    }

    [Fact]
    public void ABendGivesEachColumnItsNearestSegment()
    {
        var line = new List<RoadPoint> { new RoadPoint(0, 0, 0), new RoadPoint(20, 0, 0), new RoadPoint(20, 0, 20) };
        var cols = RoadFootprint.Columns(line, 2);
        var onSecond = cols.Find(c => c.X == 19 && c.Z == 10);
        Assert.True(onSecond.Chainage > 20 && onSecond.Chainage < 31);
        Assert.Equal(0.5, onSecond.Offset, 6);
        var seen = new HashSet<string>();
        foreach (var c in cols)
        {
            Assert.True(seen.Add(c.X + "," + c.Z), "a column came twice");
        }
    }

    [Fact]
    public void FillSlopesDownToTheGroundAndCutSlopesUpToIt()
    {
        Assert.Equal(10, RoadFootprint.TargetHeight(10, 4, 3, 3, 0.5));         // on the paving
        Assert.Equal(9, RoadFootprint.TargetHeight(10, 4, 5, 3, 0.5));          // a 1:2 bank, 2 out
        Assert.Equal(4, RoadFootprint.TargetHeight(10, 4, 30, 3, 0.5));         // far out: the ground itself
        Assert.Equal(11, RoadFootprint.TargetHeight(10, 16, 5, 3, 0.5));        // a cut face
        Assert.Equal(16, RoadFootprint.TargetHeight(10, 16, 30, 3, 0.5));
    }

    [Fact]
    public void SlopeReachIsTheHeightOverTheSlope()
    {
        Assert.Equal(12, RoadFootprint.SlopeReach(6, 0.5), 6);
        Assert.Equal(0, RoadFootprint.SlopeReach(6, 0));
    }
}
