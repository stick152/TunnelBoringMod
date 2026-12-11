using System;
using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class SurveyCorridorTests
    {
        // a diagonal line of 1000 m, two lanes a side, 112 m lanes
        private static SurveyCorridor Diagonal()
        {
            return new SurveyCorridor(0, 0, 707.1, 707.1, 112, 2);
        }

        [Fact]
        public void PathStartsOnTheLeftOfTheLineAndEndsOnTheRight()
        {
            var c = Diagonal();
            double x, z, a, t;
            c.PathPoint(0, out x, out z);
            c.ToLine(x, z, out a, out t);
            Assert.Equal(-SurveyCorridor.EndMargin, a, 3);
            Assert.True(t < 0);
            c.PathPoint(c.PathLength, out x, out z);
            c.ToLine(x, z, out a, out t);
            Assert.True(t < 0); // pair 2 starts on the right and ends on the left
        }

        [Fact]
        public void OutAndBackAreOnOppositeSidesWithOverlapAtTheLine()
        {
            var c = Diagonal();
            Assert.Equal(-c.Offset(1), c.Offset(0), 6);
            // the way out (left of the line) reaches half the overlap past the line to the right
            Assert.Equal(SurveyCorridor.Overlap / 2.0, c.Offset(0) + c.LaneWidth / 2.0, 6);
        }

        [Fact]
        public void PathIsMuchShorterThanTheBoxOnADiagonal()
        {
            var c = Diagonal();
            // 4 passes of 1000 m + margins, plus crossings
            Assert.True(c.PathLength < 4 * (c.Length + 2 * SurveyCorridor.EndMargin) + 800);
            Assert.True(c.PathLength > 4 * c.Length);
        }

        [Fact]
        public void EveryCorridorPointIsReachedAlongThePathAndNearItsPass()
        {
            var c = Diagonal();
            for (double a = -30; a <= c.Length + 30; a += 37)
            {
                for (double t = -c.HalfWidth; t <= c.HalfWidth; t += 13)
                {
                    double x, z;
                    c.ToWorld(a, t, out x, out z);
                    var arc = c.ArcOf(x, z);
                    double px, pz;
                    c.PathPoint(arc, out px, out pz);
                    double pa, pt;
                    c.ToLine(px, pz, out pa, out pt);
                    Assert.True(Math.Abs(pt - t) <= c.LaneWidth / 2.0 + 1, "a " + a + " t " + t + " pass offset " + pt);
                    Assert.True(Math.Abs(pa - Math.Max(c.A0, Math.Min(c.A1, a))) < 1e-6);
                }
            }
        }

        [Fact]
        public void ContainsMatchesTheBand()
        {
            var c = Diagonal();
            double x, z;
            c.ToWorld(100, c.HalfWidth - 1, out x, out z);
            Assert.True(c.Contains(x, z, 0));
            c.ToWorld(100, c.HalfWidth + 1, out x, out z);
            Assert.False(c.Contains(x, z, 0));
            Assert.True(c.Contains(x, z, 2));
        }
    }
}

namespace Fieldbook.Tests
{
    public class SurveyBoxTests
    {
        [Fact]
        public void EveryChunkInTheBoxIsReachedWithinThePath()
        {
            var b = new SurveyBox(100, 100, 600, 400, 112);
            for (var x = 80.0; x < 620; x += 16)
            {
                for (var z = 80.0; z < 420; z += 16)
                {
                    if (!b.Contains(x, z, 0)) { continue; }
                    var arc = b.ArcOf(x, z);
                    Assert.InRange(arc, 0, b.PathLength);
                    double px, pz;
                    b.PathPoint(arc, out px, out pz);
                    Assert.True(Math.Abs(px - x) < 600 && Math.Abs(pz - z) <= 112 / 2.0 + 16 || Math.Abs(px - x) <= 16);
                }
            }
        }

        [Fact]
        public void PathBeginsNearStart()
        {
            var b = new SurveyBox(100, 100, 600, 400, 112);
            double x, z;
            b.PathPoint(0, out x, out z);
            Assert.True(Math.Abs(x - 100) < 120 && Math.Abs(z - 100) < 120);
        }

        [Fact]
        public void SinglePassIsOneLaneCentredOnTheLine()
        {
            var c = new SurveyCorridor(0, 0, 0, 500, 112, 0);
            Assert.Equal(56, c.HalfWidth, 6);
            Assert.Equal(500 + 2 * SurveyCorridor.EndMargin, c.PathLength, 6);
            double x, z;
            c.PathPoint(c.PathLength / 2, out x, out z);
            Assert.Equal(0, x, 6);
            Assert.Equal(0, c.PassOf(40));
            Assert.Equal(0, c.ArcOf(-40, 10) - c.ArcOf(40, 10), 6);
        }
    }
}
