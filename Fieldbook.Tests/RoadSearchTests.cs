using System.Linq;
using System;
using System.Collections.Generic;
using TunnelBoringMod;
using Xunit;

public class RoadSearchTests
{
    private static RoadQuery Flat(int ex, int ez)
    {
        return new RoadQuery { StartX = 0, StartZ = 0, EndX = ex, EndZ = ez, Ground = (x, z) => 10.0 };
    }

    private static double Length(List<RoadPoint> path)
    {
        double len = 0;
        for (var i = 1; i < path.Count; i++)
        {
            len += Math.Sqrt((path[i].X - path[i - 1].X) * (path[i].X - path[i - 1].X) + (path[i].Z - path[i - 1].Z) * (path[i].Z - path[i - 1].Z));
        }

        return len;
    }

    [Fact]
    public void AcrossFlatGroundTheRoadIsNearlyStraight()
    {
        var r = RoadSearch.Find(Flat(400, 160));
        Assert.Null(r.Failure);
        var direct = Math.Sqrt(400 * 400 + 160 * 160);
        Assert.True(r.Length < direct * 1.09, "length " + r.Length + " direct " + direct);
        Assert.Equal(0, r.Path[0].X);
        Assert.Equal(400, r.Path[r.Path.Count - 1].X);
    }

    [Fact]
    public void ARoadGoesThroughTheGapInAWall()
    {
        var q = Flat(240, 0);
        q.Extra = (x, z) => (x >= 112 && x <= 128 && Math.Abs(z - 40) > 16) ? double.PositiveInfinity : 0; // a wall across the way with a gap near z = 40
        var r = RoadSearch.Find(q);
        Assert.Null(r.Failure);
        var cross = r.Path.FindAll(p => p.X >= 112 && p.X <= 128);
        Assert.NotEmpty(cross);
        Assert.All(cross, p => Assert.True(Math.Abs(p.Z - 40) <= 16));
    }

    [Fact]
    public void ASteepRidgeIsCrossedWhereItIsLow()
    {
        var q = Flat(240, 0);
        // a ridge 30 blocks high along x = 120 (slopes steeper than the limit), except a pass near z = -48 where it is only 4 high
        q.Ground = (x, z) =>
        {
            var d = Math.Abs(x - 120);
            if (d > 24) return 10.0;
            var top = Math.Abs(z + 48) < 16 ? 4.0 : 30.0;
            return 10.0 + top * (1 - d / 24.0);
        };
        var r = RoadSearch.Find(q);
        Assert.Null(r.Failure);
        var atRidge = r.Path.FindAll(p => Math.Abs(p.X - 120) < 6);
        Assert.NotEmpty(atRidge);
        Assert.True(atRidge[0].Z < -20, "crossed at z " + atRidge[0].Z);
        Assert.Empty(RoadMath.Check(r.Path, 0.12 * 1.7, 0));
    }

    [Fact]
    public void UnknownGroundAtTheEndsFailsPlainly()
    {
        var q = Flat(200, 0);
        q.Ground = (x, z) => x > 100 ? double.NaN : 10.0;
        var r = RoadSearch.Find(q);
        Assert.NotNull(r.Failure);
        Assert.Contains("not known", r.Failure);
    }

    [Fact]
    public void NoWayThroughIsReported()
    {
        var q = Flat(240, 0);
        q.Extra = (x, z) => (x >= 112 && x <= 128) ? double.PositiveInfinity : 0; // a wall with no gap, wider than the search window
        q.MarginCells = 2;
        var r = RoadSearch.Find(q);
        Assert.NotNull(r.Failure);
    }

    [Fact]
    public void TurnsAreSpacedSoCornersCanBeRounded()
    {
        var q = Flat(400, 100);
        q.MinRadius = 40;
        var r = RoadSearch.Find(q);
        Assert.Null(r.Failure);
        var gap = RoadSearch.TurnGap(40, 8);
        // heading of each lattice step; between two changes there must be at least gap straight steps
        var heads = new List<int>();
        for (var i = 1; i < r.Path.Count; i++)
        {
            heads.Add(Math.Sign(r.Path[i].X - r.Path[i - 1].X) * 3 + Math.Sign(r.Path[i].Z - r.Path[i - 1].Z));
        }

        var last = -1000;
        for (var i = 1; i < heads.Count; i++)
        {
            if (heads[i] != heads[i - 1])
            {
                Assert.True(i - last > gap, "turns at steps " + last + " and " + i + ", gap " + gap);
                last = i;
            }
        }
    }

    [Fact]
    public void SimplifyKeepsTheShapeWithinTolerance()
    {
        var path = new List<RoadPoint>();
        for (var i = 0; i <= 10; i++) path.Add(new RoadPoint(i * 8, 0, 0));
        for (var i = 1; i <= 10; i++) path.Add(new RoadPoint(80, 0, i * 8));
        var s = RoadSearch.Simplify(path, 3);
        Assert.Equal(3, s.Count);
        Assert.Equal(80, s[1].X);
        Assert.Equal(0, s[1].Z);
    }

    [Fact]
    public void TurnGapGrowsWithTheRadius()
    {
        Assert.True(RoadSearch.TurnGap(60, 8) > RoadSearch.TurnGap(20, 8));
        Assert.Equal(1, RoadSearch.TurnGap(1, 8));
    }

    [Fact]
    public void ARightAngleBecomesAnArcOfTheRadius()
    {
        var path = new List<RoadPoint> { new RoadPoint(0, 0, 0), new RoadPoint(100, 0, 0), new RoadPoint(100, 0, 100) };
        int tight;
        var arc = RoadSearch.Fillet(path, 20, 22.5, out tight);
        Assert.Equal(0, tight);
        Assert.Equal(0, arc[0].X);
        Assert.Equal(100, arc[arc.Count - 1].Z);
        Assert.Equal(80, arc[1].X, 6);
        Assert.Equal(20, arc[arc.Count - 2].Z, 6);
        for (var i = 1; i < arc.Count - 1; i++)
        {
            var d = Math.Sqrt((arc[i].X - 80) * (arc[i].X - 80) + (arc[i].Z - 20) * (arc[i].Z - 20));
            Assert.Equal(20, d, 6);
        }

        for (var i = 2; i < arc.Count - 2; i++)
        {
            Assert.Equal(20, RoadMath.TurnRadius(arc[i - 1], arc[i], arc[i + 1]), 3);
        }
    }

    [Fact]
    public void ACornerWithoutRoomGetsASmallerArcAndIsCounted()
    {
        var path = new List<RoadPoint> { new RoadPoint(0, 0, 0), new RoadPoint(30, 0, 0), new RoadPoint(30, 0, 30), new RoadPoint(60, 0, 30) };
        int tight;
        RoadSearch.Fillet(path, 40, 22.5, out tight);
        Assert.Equal(2, tight);
    }

    [Fact]
    public void AStraightPathIsUnchanged()
    {
        var path = new List<RoadPoint> { new RoadPoint(0, 0, 0), new RoadPoint(50, 0, 0), new RoadPoint(100, 0, 0) };
        int tight;
        Assert.Equal(3, RoadSearch.Fillet(path, 30, 22.5, out tight).Count);
    }

    [Fact]
    public void TheRoadKeepsItsClearanceFromAForbiddenColumn()
    {
        var q = Flat(240, 0);
        q.Clearance = 16;
        q.Extra = (x, z) => (x == 120 && z == 0) ? double.PositiveInfinity : 0;
        var r = RoadSearch.Find(q);
        Assert.Null(r.Failure);
        foreach (var p in r.Path)
        {
            Assert.True(Math.Sqrt((p.X - 120) * (p.X - 120) + p.Z * p.Z) >= 16, "point " + p.X + "," + p.Z);
        }
    }

    // a steep wall across the way with a low pass 400 blocks to the side: far outside the box round START and END
    private static RoadQuery WallWithPass()
    {
        var q = Flat(200, 0);
        q.Ground = (x, z) => (x >= 96 && x <= 112 && z > -400 && z < 380) ? 200.0 : 10.0;
        return q;
    }

    [Fact]
    public void WithoutTheSurveyWindowTheSearchCannotReachTheFarPass()
    {
        Assert.NotNull(RoadSearch.Find(WallWithPass()).Failure);
    }

    [Fact]
    public void TheSurveyWindowLetsTheRoadGoRoundTheWall()
    {
        var q = WallWithPass();
        q.HasWindow = true;
        q.WindowMinX = -50;
        q.WindowMaxX = 250;
        q.WindowMinZ = -450;
        q.WindowMaxZ = 450;
        var r = RoadSearch.Find(q);
        Assert.Null(r.Failure);
        Assert.True(r.Length > 800, "length " + r.Length);
    }

    // a steep wall right across the way, 50 blocks above the plain
    private static RoadQuery WallAcross()
    {
        var q = Flat(200, 0);
        q.Ground = (x, z) => (x >= 96 && x <= 112) ? 60.0 : 10.0;
        q.MarginCells = 4;
        return q;
    }

    [Fact]
    public void WithoutTunnelsAWallAcrossTheWayStopsTheRoad()
    {
        Assert.NotNull(RoadSearch.Find(WallAcross()).Failure);
    }

    [Fact]
    public void WithTunnelsTheRoadBoresThroughTheWall()
    {
        var q = WallAcross();
        q.AllowTunnels = true;
        var r = RoadSearch.Find(q);
        Assert.Null(r.Failure);
        Assert.Equal(r.Path.Count - 1, r.SegmentTunnel.Count);
        var tunnels = 0;
        for (var i = 0; i < r.SegmentTunnel.Count; i++)
        {
            if (r.SegmentTunnel[i])
            {
                tunnels++;
                Assert.True(r.Path[i].X < 96 && r.Path[i + 1].X > 112, "the tunnel runs from " + r.Path[i].X + " to " + r.Path[i + 1].X);
            }
        }

        Assert.Equal(1, tunnels);
    }

    [Fact]
    public void FlatGroundHasNoTunnelEvenWhenTunnelsAreAllowed()
    {
        var q = Flat(300, 40);
        q.AllowTunnels = true;
        var r = RoadSearch.Find(q);
        Assert.Null(r.Failure);
        Assert.DoesNotContain(true, r.SegmentTunnel);
    }

    [Fact]
    public void ARoadGoesRoundAWallWhenThatIsCheaperThanBoring()
    {
        var q = Flat(200, 0);
        q.Ground = (x, z) => (x >= 96 && x <= 112 && z > -40) ? 60.0 : 10.0; // the wall ends 40 blocks to one side
        q.MarginCells = 8;
        q.AllowTunnels = true;
        q.Weights.TunnelPerBlock = 6;
        var r = RoadSearch.Find(q);
        Assert.Null(r.Failure);
        Assert.DoesNotContain(true, r.SegmentTunnel);
    }

    private static RoadQuery SideSlope(double earthworkWeight)
    {
        var q = Flat(200, 0);
        q.Ground = (x, z) => z < 40 ? 10 + 0.1 * z : 14.0;   // a cross slope near the line, flat ground 40 blocks to one side
        q.MarginCells = 8;
        q.Weights.CutPerBlock = earthworkWeight;
        q.Weights.FillPerBlock = earthworkWeight;
        return q;
    }

    [Fact]
    public void CheapEarthworkKeepsTheRoadStraightAcrossASideSlope()
    {
        var r = RoadSearch.Find(SideSlope(0));
        Assert.Null(r.Failure);
        Assert.True(r.Path.Max(p => Math.Abs(p.Z)) < 10);
    }

    [Fact]
    public void DearEarthworkMakesTheRoadSeekFlatGround()
    {
        var r = RoadSearch.Find(SideSlope(50));
        Assert.Null(r.Failure);
        Assert.True(r.Path.Max(p => p.Z) > 30, "the road reached z " + r.Path.Max(p => p.Z));
    }

    [Fact]
    public void TheBreakdownPricesEachKindOfWork()
    {
        var w = new RoadCostWeights { CutPerBlock = 2, FillPerBlock = 3, PavingPerBlock = 0.5, TunnelPerBlock = 4, TunnelArea = 10 };
        var b = RoadCostBreakdown.OfRoad(100, 6, 10, 20);
        b.Add(RoadCostBreakdown.OfTunnel(5, w));
        Assert.Equal(10 * 2 + 20 * 3 + 600 * 0.5 + 50 * 4, b.Total(w), 6);
    }

    [Fact]
    public void ATunnelCanRunAlongADiagonalStripOfKnownGround()
    {
        var q = new RoadQuery { StartX = 0, StartZ = 0, EndX = 100, EndZ = 200, MarginCells = 4 };
        q.Ground = (x, z) => Math.Abs(2.0 * x - z) > 40 ? double.NaN : (z >= 90 && z <= 150 ? 60.0 : 10.0);   // only a thin strip along the line is known, with a ridge across it
        q.AllowTunnels = true;
        var r = RoadSearch.Find(q);
        Assert.Null(r.Failure);
        Assert.Contains(true, r.SegmentTunnel);
    }

    // two ridges with a shallow valley between them: bored as one tunnel while the gap is short
    private static RoadQuery TwoRidges(int gap)
    {
        var q = new RoadQuery { StartX = 0, StartZ = 0, EndX = 704 + gap, EndZ = 0, AllowTunnels = true, MarginCells = 2 };
        Func<int, int, int, double> ridge = (x, from, to) => Math.Max(0, Math.Min(50, 2 * Math.Min(x - from, to - x)));   // flanks too steep for a road
        q.Ground = (x, z) => 10 + Math.Max(ridge(x, 40, 352) + ridge(x, 352 + gap, 664 + gap), x >= 340 && x <= 364 + gap ? 12 : 0);   // the gap stands 12 above the two ends: room to stay under it
        return q;
    }

    private static int Tunnels(RoadResult r)
    {
        var n = 0;
        for (var i = 0; i < r.SegmentTunnel.Count; i++)
        {
            if (r.SegmentTunnel[i] && (i == 0 || !r.SegmentTunnel[i - 1])) n++;
        }

        return n;
    }

    [Fact]
    public void AShortGapBetweenTwoRidgesStaysUnderground()
    {
        var r = RoadSearch.Find(TwoRidges(96));
        Assert.Null(r.Failure);
        Assert.Equal(1, Tunnels(r));
    }

    [Fact]
    public void ALongGapBetweenTwoRidgesIsRoad()
    {
        var r = RoadSearch.Find(TwoRidges(304));
        Assert.Null(r.Failure);
        Assert.Equal(2, Tunnels(r));
    }

    [Fact]
    public void TunnelMouthsAreSquareToTheAxes()
    {
        var q = new RoadQuery { StartX = 0, StartZ = 0, EndX = 400, EndZ = 304, AllowTunnels = true, MarginCells = 8 };
        q.Ground = (x, z) => 10 + Math.Max(0, Math.Min(50, 2 * Math.Min(x + z - 240, 460 - x - z)));   // a ridge across the way on the diagonal
        var r = RoadSearch.Find(q);
        Assert.Null(r.Failure);
        Assert.Contains(true, r.SegmentTunnel);
        Func<int, bool> square = i => r.Path[i].X == r.Path[i + 1].X || r.Path[i].Z == r.Path[i + 1].Z;
        for (var i = 0; i < r.SegmentTunnel.Count; i++)
        {
            if (!r.SegmentTunnel[i]) continue;
            if (i > 0 && !r.SegmentTunnel[i - 1]) Assert.True(square(i - 1), "the road into the mouth at " + r.Path[i].X + "," + r.Path[i].Z);
            if (i + 1 < r.SegmentTunnel.Count && !r.SegmentTunnel[i + 1]) Assert.True(square(i + 1), "the road out of the mouth at " + r.Path[i + 1].X + "," + r.Path[i + 1].Z);
        }
    }

    [Fact]
    public void SimplifyingKeepsTheStraightRunIntoAMouth()
    {
        var path = new List<RoadPoint> { new RoadPoint(0, 0, 0), new RoadPoint(8, 0, 4), new RoadPoint(16, 0, 4), new RoadPoint(24, 0, 4) };
        var s = RoadSearch.SimplifyToMouths(path, 6, false, true);
        var last = s[s.Count - 1];
        Assert.Equal(last.Z, s[s.Count - 2].Z);
    }

    [Fact]
    public void AnExistingRoadPullsTheNewRoadOntoIt()
    {
        var q = Flat(200, 0);
        q.MarginCells = 8;
        q.OnRoad = (x, z) => z == -32 && x >= 0 && x <= 200;
        var r = RoadSearch.Find(q);
        Assert.Null(r.Failure);
        Assert.True(r.Path.Min(p => p.Z) <= -28, "the road reached z " + r.Path.Min(p => p.Z));
        Assert.True(r.ReusedLength > 100, "reused " + r.ReusedLength);
    }

    [Fact]
    public void AnExistingRoadThatClimbsTooSteeplyIsNotReused()
    {
        var q = Flat(200, 0);
        q.MarginCells = 8;
        q.Ground = (x, z) => z <= -24 ? 10 + (x % 16) * 1.0 : 10.0;   // the ground along the road zigzags far beyond the grade limit
        q.OnRoad = (x, z) => z == -32 && x >= 0 && x <= 200;
        var r = RoadSearch.Find(q);
        Assert.Null(r.Failure);
        Assert.Equal(0, r.ReusedLength, 6);
    }
}
