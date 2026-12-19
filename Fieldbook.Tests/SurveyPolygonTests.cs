using System;
using TunnelBoringMod;
using Xunit;

public class SurveyPolygonTests
{
    private static readonly double[] BoxX = { 0, 100, 100, 0 };
    private static readonly double[] BoxZ = { 0, 0, 60, 60 };
    private static readonly double[] LX = { 0, 100, 100, 50, 50, 0 };   // an L shape: the top right quarter is missing
    private static readonly double[] LZ = { 0, 0, 40, 40, 80, 80 };

    [Fact]
    public void ABoxIsFlownInLanesAcrossItsLongSide()
    {
        var a = new SurveyPolygon(BoxX, BoxZ, 20, 0, 0);
        Assert.Equal(3 * 100 + 2 * 20, a.PathLength, 3); // 3 lanes of 100 m and two 20 m connectors
        double x, z;
        a.PathPoint(0, out x, out z);
        Assert.Equal(0, x, 3);
        Assert.Equal(10, z, 3);
        a.PathPoint(100, out x, out z);
        Assert.Equal(100, x, 3);
    }

    [Fact]
    public void ThePathBeginsAtTheCornerNearestTheStart()
    {
        var a = new SurveyPolygon(BoxX, BoxZ, 20, 100, 60);
        double x, z;
        a.PathPoint(0, out x, out z);
        Assert.Equal(100, x, 3);
        Assert.Equal(50, z, 3);
    }

    [Fact]
    public void ALaneOfAnLShapeStopsWhereTheOutlineDoes()
    {
        var a = new SurveyPolygon(LX, LZ, 20, 0, 0);
        // lanes at z 10 and 30 reach x 100; lanes at z 50 and 70 only reach x 50
        double x, z;
        a.PathPoint(a.ArcOf(10, 50), out x, out z);
        Assert.Equal(50, z, 1);
        Assert.True(a.Contains(75, 20, 0));
        Assert.False(a.Contains(75, 60, 0));
        Assert.True(a.Contains(75, 60, 25)); // within the slack of the notch's edge
    }

    [Fact]
    public void ArcOfFindsAPointOnThePath()
    {
        var a = new SurveyPolygon(BoxX, BoxZ, 20, 0, 0);
        foreach (var arc in new[] { 10.0, 50.0, 90.0, 130.0, 200.0, 250.0, 330.0 }) // on the lanes, not the connectors
        {
            double x, z;
            a.PathPoint(arc, out x, out z);
            var back = a.ArcOf(x, z);
            double bx, bz;
            a.PathPoint(back, out bx, out bz);
            Assert.True(Math.Abs(bx - x) < 1.5 && Math.Abs(bz - z) < 1.5, arc + " came back as " + back);
        }
    }

    [Fact]
    public void AnySizeOfPolygonHasAPath()
    {
        var thin = new SurveyPolygon(new double[] { 0, 200, 200 }, new double[] { 0, 0, 3 }, 112, 0, 0);
        Assert.True(thin.PathLength > 0);
        double x, z;
        thin.PathPoint(thin.PathLength, out x, out z);
        Assert.True(thin.Contains(x, z, 5));
    }

    [Theory]
    [InlineData(24f)]
    [InlineData(12f)]
    public void AreaSpotsCoverThePolygon(float reach)
    {
        var spots = GateMath.AreaSpots(LX, LZ, reach);
        var total = 0;
        var covered = 0;
        for (var x = 1.0; x < 100; x += 2)
        {
            for (var z = 1.0; z < 80; z += 2)
            {
                if (!SurveyPolygon.Inside(LX, LZ, x, z))
                {
                    continue;
                }

                total++;
                foreach (var s in spots)
                {
                    if ((x - s.X) * (x - s.X) + (z - s.Z) * (z - s.Z) <= reach * reach)
                    {
                        covered++;
                        break;
                    }
                }
            }
        }

        Assert.True(covered >= total * 0.97, covered + " of " + total + " with " + spots.Count + " spots");
    }

    [Fact]
    public void ATinyAreaGetsOneStation()
    {
        Assert.Single(GateMath.AreaSpots(new double[] { 0, 5, 5, 0 }, new double[] { 0, 0, 5, 5 }, 24f));
    }
}
