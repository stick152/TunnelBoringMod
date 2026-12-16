using System;
using TunnelBoringMod;
using Xunit;

public class RidgeFinderTests
{
    // a tent-roof ridge running east-west (compass heading 90) along z = 0, falling 0.15 per metre to each side
    private static double Tent(double x, double z) { return 50 - 0.15 * Math.Abs(z); }

    private static RidgeQuery Box(Func<double, double, double> ground)
    {
        return new RidgeQuery { MinX = -200, MaxX = 200, MinZ = -150, MaxZ = 150, Ground = ground, Count = 3 };
    }

    [Fact]
    public void ARidgeIsFoundAlongItsCrest()
    {
        var sites = RidgeFinder.Find(Box(Tent));
        Assert.NotEmpty(sites);
        var best = sites[0];
        Assert.Equal(90, best.Heading, 6);
        Assert.InRange(best.Z, -16, 16);
        Assert.True(best.Drop >= 2);
    }

    [Fact]
    public void FlatGroundHasNoRidgeButIsFoundWhenNoneIsNeeded()
    {
        var q = Box((x, z) => 40);
        Assert.Empty(RidgeFinder.Find(q));
        q.MinDrop = 0;
        var sites = RidgeFinder.Find(q);
        Assert.NotEmpty(sites);
        Assert.Equal(0, sites[0].Earthwork, 6);
    }

    [Fact]
    public void ASlopeAlongTheStripBeyondTheLimitIsRejected()
    {
        // the ridge itself climbs at 8 percent, over the 3 percent limit: only headings across it could pass, and those have no crest
        var sites = RidgeFinder.Find(Box((x, z) => 50 + 0.08 * x - 0.15 * Math.Abs(z)));
        Assert.DoesNotContain(sites, s => Math.Abs(s.Heading - 90) < 1);
    }

    [Fact]
    public void WaterOrAStructureOnTheStripRulesItOut()
    {
        var q = Box(Tent);
        q.Blocked = (x, z) => Math.Abs(z) < 6; // a stream along the crest
        var sites = RidgeFinder.Find(q);
        Assert.DoesNotContain(sites, s => Math.Abs(s.Heading - 90) < 1 && Math.Abs(s.Z) < 20);
    }

    [Fact]
    public void UnknownGroundRulesAStripOut()
    {
        var q = Box((x, z) => x > 0 ? double.NaN : Tent(x, z));
        var sites = RidgeFinder.Find(q);
        Assert.All(sites, s => Assert.True(s.X < 0));
    }

    [Fact]
    public void SitesAreSpreadOutAndRankedByEarthwork()
    {
        var q = Box(Tent);
        q.MinDrop = 0;
        var sites = RidgeFinder.Find(q);
        for (var i = 1; i < sites.Count; i++)
        {
            Assert.True(sites[i].Earthwork >= sites[i - 1].Earthwork);
        }

        for (var i = 0; i < sites.Count; i++)
        {
            for (var j = i + 1; j < sites.Count; j++)
            {
                var d = Math.Sqrt(Math.Pow(sites[i].X - sites[j].X, 2) + Math.Pow(sites[i].Z - sites[j].Z, 2));
                Assert.True(d >= 60);
            }
        }
    }

    [Fact]
    public void EarthworkOfALevelStripThroughAHillIsCountedAsCutAndFill()
    {
        // a bump 4 m high under a strip: the fit cuts the top and fills the sides, so both are non-zero
        var q = Box((x, z) => 40 + 4 * Math.Exp(-(x * x + z * z) / 900));
        q.MinDrop = 0;
        q.MaxGrade = 0.5;
        q.Count = 100000;
        q.ClearOf = 1;
        var s = RidgeFinder.Find(q).Find(v => Math.Abs(v.X) < 20 && Math.Abs(v.Z) < 20);
        Assert.NotNull(s);
        Assert.True(s.Cut > 0 && s.Fill > 0);
    }
}
