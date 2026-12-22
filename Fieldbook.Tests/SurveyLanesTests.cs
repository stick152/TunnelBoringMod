using System;
using TunnelBoringMod;
using Xunit;

public class SurveyLanesTests
{
    private static readonly double[] BoxX = { 0, 1000, 1000, 0 };
    private static readonly double[] BoxZ = { 0, 0, 600, 600 };

    [Theory] // the flier, and where the first lane begins and ends
    [InlineData(400, -300, 56, 0, 56, 600)]         // area to the north: north-south lanes from the south side
    [InlineData(400, 900, 56, 600, 56, 0)]          // to the south: from the north side
    [InlineData(-300, 100, 0, 50, 1000, 50)]        // to the east: east-west lanes from the west side
    [InlineData(1300, 500, 1000, 550, 0, 550)]      // to the west: from the east side
    [InlineData(-100, -300, 56, 0, 56, 600)]        // north-east, mostly north
    [InlineData(1500, 700, 1000, 550, 0, 550)]      // south-west, mostly west
    public void LanesRunAwayFromTheFlierAndBeginOnTheNearSide(double sx, double sz, double x0, double z0, double x1, double z1)
    {
        var a = new SurveyPolygon(BoxX, BoxZ, 112, sx, sz);
        double x, z;
        a.PathPoint(0, out x, out z);
        Assert.Equal(x0, x, 0);
        Assert.InRange(z, z0 - 6, z0 + 6);
        a.PathPoint(x0 == x1 ? 600 : 1000, out x, out z);
        Assert.Equal(x1, x, 0);
        Assert.InRange(z, z1 - 6, z1 + 6);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(8)]
    [InlineData(12)]
    public void EveryDroneOfASwarmBeginsOnTheNearSide(int drones)
    {
        var lanes = new SurveyPolygon(BoxX, BoxZ, 112, 500, -200).Lanes(drones);
        var work = new int[lanes.Count];
        for (var i = 0; i < work.Length; i++) { work[i] = 10; }
        var starts = SurveyLanes.Share(work, drones);
        Assert.Equal(Math.Min(drones, lanes.Count), starts.Count - 1);
        for (var s = 0; s + 1 < starts.Count; s++)
        {
            Assert.True(starts[s + 1] > starts[s]);
            double x, z;
            new LanePath(lanes.GetRange(starts[s], starts[s + 1] - starts[s])).PathPoint(0, out x, out z);
            Assert.Equal(0, z, 3);
        }
    }

    [Fact]
    public void ACorridorSharedOutBeginsAtItsStartEnd()
    {
        var c = new SurveyCorridor(0, 0, 0, 500, 112, 2);
        var lanes = c.Lanes(8);
        Assert.Equal(8, lanes.Count);
        foreach (var l in lanes) { Assert.Equal(-SurveyCorridor.EndMargin, l.Z0, 3); }
    }

    [Fact]
    public void ArcOfFollowsTheLanesThereAndBack()
    {
        var lanes = new SurveyPolygon(BoxX, BoxZ, 112, 500, -200).Lanes(1);
        var path = new LanePath(lanes.GetRange(0, 2));
        double x, z;
        foreach (var arc in new[] { 10.0, 300.0, 590.0, 800.0 })
        {
            path.PathPoint(arc, out x, out z);
            Assert.Equal(arc, path.ArcOf(x, z), 3);
        }
    }

    [Fact]
    public void ACarriedOnSurveyBeginsOnTheNearSideOfWhatIsLeft()
    {
        // the southern half is read and the flier is over it: what is left is to the north, so north-south lanes from its south edge
        var left = new SurveyPolygon(BoxX, BoxZ, 112, 500, -200).Within(0, 304, 1008, 608, 500, 100);
        double x, z, x2, z2;
        left.PathPoint(0, out x, out z);
        left.PathPoint(100, out x2, out z2);
        Assert.Equal(304, z, 3);
        Assert.Equal(x, x2, 3);
        Assert.True(z2 > z);
    }

    [Fact]
    public void ANarrowStripLeftOverStillSharesAmongSeveralDrones()
    {
        var left = new SurveyPolygon(BoxX, BoxZ, 112, 500, -200).Within(896, 0, 1008, 608, 950, -200);
        Assert.Equal(3, left.Lanes(8).Count);
    }

    [Fact]
    public void SharesHoldWorkEvenWhenItIsUneven()
    {
        var starts = SurveyLanes.Share(new[] { 0, 0, 500, 1, 1, 0 }, 3);
        Assert.Equal(4, starts.Count);
        int[] work = { 0, 0, 500, 1, 1, 0 };
        for (var s = 0; s + 1 < starts.Count; s++)
        {
            var sum = 0;
            for (var i = starts[s]; i < starts[s + 1]; i++) { sum += work[i]; }
            Assert.True(sum > 0);
        }
    }
}
