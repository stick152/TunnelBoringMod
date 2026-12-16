using System;
using TunnelBoringMod;
using Xunit;

public class RoadMathTests
{
    private static RoadPoint P(double x, double y, double z) { return new RoadPoint(x, y, z); }

    [Fact]
    public void GradeOfThreeOverFifty()
    {
        Assert.Equal(0.06, RoadMath.Grade(P(0, 0, 0), P(30, 3, 40)), 6);
        Assert.Equal(0.0, RoadMath.Grade(P(0, 5, 0), P(10, 5, 0)), 6);
        Assert.True(double.IsPositiveInfinity(RoadMath.Grade(P(1, 0, 1), P(1, 4, 1))));
    }

    [Fact]
    public void RadiusOfARightAngleTriple()
    {
        Assert.Equal(Math.Sqrt(2) / 2, RoadMath.TurnRadius(P(0, 0, 0), P(1, 0, 0), P(1, 0, 1)), 6);
        Assert.Equal(50.0, RoadMath.TurnRadius(P(-50, 0, 0), P(0, 0, 50), P(50, 0, 0)), 6);
        Assert.True(double.IsPositiveInfinity(RoadMath.TurnRadius(P(0, 0, 0), P(5, 0, 0), P(9, 0, 0))));
    }

    [Fact]
    public void CheckFlagsAStepSlopeAndATightBend()
    {
        var pts = new[] { P(0, 0, 0), P(10, 0, 0), P(10, 3, 10), P(20, 3, 10) };
        var problems = RoadMath.Check(pts, 0.1, 15);
        Assert.Contains(problems, p => p.What == "grade" && p.Index == 2);
        Assert.Contains(problems, p => p.What == "bend");
        Assert.Empty(RoadMath.Check(new[] { P(0, 0, 0), P(50, 2, 0), P(100, 4, 0) }, 0.1, 15));
    }

    [Fact]
    public void DesignProfileKeepsToTheGradeAndTheEnds()
    {
        var ground = new double[] { 10, 10, 10, 30, 10, 10, 10 }; // a 20 block spike
        var design = RoadMath.DesignProfile(ground, 8, 0.1);
        Assert.Equal(10, design[0]);
        Assert.Equal(10, design[6]);
        for (var i = 1; i < design.Length; i++)
        {
            Assert.True(Math.Abs(design[i] - design[i - 1]) <= 0.8 + 1e-6);
        }

        double cut, fill;
        RoadMath.CutFill(ground, design, 8, 6, out cut, out fill);
        Assert.True(cut > 0);
        Assert.Equal(0, fill, 6);
    }

    [Fact]
    public void AGentleSlopeIsLeftAlone()
    {
        var ground = new double[] { 0, 0.5, 1.0, 1.5, 2.0 };
        var design = RoadMath.DesignProfile(ground, 8, 0.1);
        Assert.Equal(ground, design);
        double cut, fill;
        RoadMath.CutFill(ground, design, 8, 6, out cut, out fill);
        Assert.Equal(0, cut + fill, 9);
    }

    [Fact]
    public void ADipIsFilled()
    {
        var ground = new double[] { 10, 10, 0, 10, 10 };
        var design = RoadMath.DesignProfile(ground, 8, 0.1);
        double cut, fill;
        RoadMath.CutFill(ground, design, 8, 6, out cut, out fill);
        Assert.True(fill > 0);
        Assert.Equal(0, cut, 6);
    }
}
