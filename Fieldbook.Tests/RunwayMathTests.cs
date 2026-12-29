using System.Collections.Generic;
using System.Linq;
using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class RunwayMathTests
    {
        [Fact]
        public void TheEndOfALongStripIsOnTheStrip()
        {
            // the bug: took off from the start of a 608 m strip heading 180, 302 m from its middle
            Assert.True(RunwayMath.DistanceToStrip(1278f, -2041f, 180f, 608f, 1277.6f, -2043.3f) < 1f);
            Assert.Equal(50f, RunwayMath.DistanceToStrip(1278f, -2041f, 180f, 608f, 1328f, -2345f), 2);
            Assert.Equal(100f, RunwayMath.DistanceToStrip(1278f, -2041f, 180f, 608f, 1278f, -1941f), 2);
        }

        [Fact]
        public void AStripHeadingNorthCoversItsLengthAndWidth()
        {
            var cols = RunwayMath.Footprint(100.5f, 200.5f, 0f, 80f, 9f);   // heading 0 = +Z
            var strip = cols.Where(c => c.OnStrip).ToList();
            Assert.InRange(strip.Count, 80 * 9 - 80, 80 * 9 + 80);           // about 720 columns, give or take an edge row
            Assert.All(strip, c => Assert.InRange(c.Z, 200, 280));
            Assert.All(strip, c => Assert.InRange(c.X, 95, 105));
            Assert.True(cols.Count > strip.Count);                           // and a margin round it
        }

        [Fact]
        public void TheFalloffReachesMarginPlusFalloffAndNoFurther()
        {
            var cols = RunwayMath.Footprint(0.5f, 0.5f, 90f, 40f, 8f, RunwayMath.FalloffWidth);
            var reach = RunwayMath.Margin + RunwayMath.FalloffWidth;
            Assert.All(cols, c => Assert.True(c.Dist <= reach + 0.001f));
            Assert.Contains(cols, c => c.Dist > reach - 1f);
            Assert.All(cols.Where(c => c.OnStrip), c => Assert.Equal(0f, c.Dist));
            Assert.Equal(RunwayMath.Footprint(0.5f, 0.5f, 90f, 40f, 8f).Count, RunwayMath.Footprint(0.5f, 0.5f, 90f, 40f, 8f, 0f).Count);
        }

        [Fact]
        public void TheFalloffIsAsWideAsTheDropNeedsAndNoWiderThanTheMost()
        {
            Assert.Equal(RunwayMath.FalloffMin, RunwayMath.FalloffFor(0f, 40f));
            Assert.Equal(RunwayMath.FalloffMin, RunwayMath.FalloffFor(2f, 40f));         // a small drop: the narrowest
            Assert.Equal(5f / RunwayMath.FalloffSlope, RunwayMath.FalloffFor(5f, 40f), 3); // five blocks: 23 m
            Assert.Equal(40f, RunwayMath.FalloffFor(20f, 40f));                          // a cliff: the most it can be
        }

        [Fact]
        public void TheFalloffSurfaceHoldsLevelThenBlendsToTheNaturalGround()
        {
            Assert.Equal(70f, RunwayMath.FalloffSurface(64f, 70f, 0f, 16f));
            Assert.Equal(70f, RunwayMath.FalloffSurface(64f, 70f, RunwayMath.Margin, 16f));
            Assert.Equal(64f, RunwayMath.FalloffSurface(64f, 70f, RunwayMath.Margin + 16f, 16f), 3);
            var mid = RunwayMath.FalloffSurface(64f, 70f, RunwayMath.Margin + 8f, 16f);
            Assert.Equal(67f, mid, 3);                                       // halfway out, halfway down
            var last = 70f;
            for (var d = RunwayMath.Margin; d <= RunwayMath.Margin + 16f; d += 1f)
            {
                var h = RunwayMath.FalloffSurface(64f, 70f, d, 16f);
                Assert.True(h <= last + 0.0001f);                            // never rises going out
                last = h;
            }
        }

        [Fact]
        public void TheMarginIsOnlyThreeMetresOut()
        {
            var cols = RunwayMath.Footprint(0.5f, 0.5f, 90f, 40f, 8f);       // heading 90 = +X
            Assert.All(cols, c => Assert.InRange(c.Across, -4f - RunwayMath.Margin, 4f + RunwayMath.Margin));
            Assert.All(cols, c => Assert.InRange(c.Along, -RunwayMath.Margin, 40f + RunwayMath.Margin));
            Assert.Contains(cols, c => c.OnStrip && c.X > 30);
        }

        [Fact]
        public void TheLevelIsTheMedianSoLittleIsMoved()
        {
            Assert.Equal(64, RunwayMath.Level(new List<int> { 60, 64, 64, 64, 70 }));
            Assert.Equal(0, RunwayMath.Level(new List<int>()));
        }

        [Fact]
        public void AColumnBelowTheLevelIsFilledAndOneAboveIsCut()
        {
            int ff, ft, cf, ct;
            RunwayMath.Needs(60, 64, 60, out ff, out ft, out cf, out ct);    // 4 low: fill 61..63, pave 64
            Assert.Equal((61, 63), (ff, ft));
            Assert.Equal(65, cf);
            Assert.Equal(60, ct);                                            // nothing above to clear (clear range is empty)
            RunwayMath.Needs(68, 64, 85, out ff, out ft, out cf, out ct);    // 4 high with a 17 m tree on it: clear 65..85
            Assert.True(ff > ft);                                            // nothing to fill
            Assert.Equal((65, 85), (cf, ct));
        }

        [Fact]
        public void TooDeepIsMoreThanEightEitherWay()
        {
            Assert.False(RunwayMath.TooDeep(60, 68));
            Assert.True(RunwayMath.TooDeep(60, 69));
            Assert.True(RunwayMath.TooDeep(72, 63));
            Assert.Equal(4, RunwayMath.Depth(60, 64));
        }
        [Fact]
        public void TheStripFollowsTheLandUpToTheMostGrade()
        {
            var along = new List<float>();
            var surf = new List<int>();
            for (var a = 0; a < 80; a++) { along.Add(a); surf.Add(60 + a / 40); }   // one step up half way along 80 m: about 1.9 % fitted
            float b, s;
            RunwayMath.Profile(along, surf, 0.015f, out b, out s);
            Assert.Equal(0.015f, s, 4);                                              // limited to 1.5 %
            RunwayMath.Profile(along, surf, 0.03f, out b, out s);
            Assert.InRange(s, 0.018f, 0.02f);                                       // allowed more, it follows
            RunwayMath.Profile(along, surf, 0f, out b, out s);
            Assert.Equal(0f, s);                                                     // 0: dead flat as before
            Assert.Equal(61, RunwayMath.LevelAt(b, s, 40f));
        }

        [Fact]
        public void TheLevelAlongTheStripRoundsToACell()
        {
            Assert.Equal(60, RunwayMath.LevelAt(60f, 0.015f, 0f));
            Assert.Equal(61, RunwayMath.LevelAt(60f, 0.015f, 40f));   // 60.6 -> 61
            Assert.Equal(61, RunwayMath.LevelAt(60f, 0.015f, 80f));   // 61.2 -> 61
            Assert.Equal(59, RunwayMath.LevelAt(60f, -0.015f, 40f));  // 59.4 -> 59
        }
            [Fact]
        public void TheDensitiesPutTheSurfaceAtAFractionalHeight()
        {
            int cell; sbyte pave, air;
            RunwayMath.Densities(60f, out cell, out pave, out air);        // a whole level: on the block face, as under a placed block
            Assert.Equal(60, cell);
            Assert.Equal(-128, pave);
            Assert.Equal(127, air);
            RunwayMath.Densities(60.4f, out cell, out pave, out air);      // 60.9: nearly full cell
            Assert.Equal(60, cell);
            Assert.True(pave < -100 && air < 20);
            RunwayMath.Densities(60.6f, out cell, out pave, out air);      // 61.1: into the next cell, which is nearly empty
            Assert.Equal(61, cell);
            Assert.True(pave > -20 && air > 100);
        }

        [Fact]
        public void ThePavingSitsOnTheBlockGridWithShortRamps()
        {
            Assert.Equal(60f, RunwayMath.OnGrid(60.3f, 0f));          // flat: a whole block
            Assert.Equal(61f, RunwayMath.OnGrid(60.7f, 0f));
            Assert.Equal(60f, RunwayMath.OnGrid(60.3f, 0.015f));      // gentle grade: flat between the steps
            Assert.Equal(60.5f, RunwayMath.OnGrid(60.5f, -0.015f), 3);
            Assert.Equal(60.3f, RunwayMath.OnGrid(60.3f, 0.1f), 3);   // too steep for a flat: as designed
            var last = 60f;
            for (var along = 0f; along < 200f; along += 1f)
            {
                var h = RunwayMath.OnGrid(60f + 0.015f * along, 0.015f);
                Assert.InRange(h - last, 0f, 1f / RunwayMath.RampLength + 0.001f);
                last = h;
            }
        }

        [Fact]
        public void TheSurfaceReadBackFromTheDensitiesIsTheOneWritten()
        {
            foreach (var want in new[] { 60f, 60.2f, 60.45f, 60.55f, 60.8f })
            {
                int cell; sbyte pave, air;
                RunwayMath.Densities(want, out cell, out pave, out air);
                Assert.InRange(RunwayMath.SurfaceFrom(cell, pave, air), want - 0.02f, want + 0.02f);
            }
        }

        [Fact]
        public void TheBatterIsLevelOnTheShoulderThenAtMostAQuarterAndGradingTwiceChangesNothing()
        {
            // 5 blocks of hill beside a strip paved at 60: the shoulder (to the margin) is cut to 60, then the bank climbs 1 in 4, and the hill's own height takes over where it is lower than the bank
            Assert.Equal(60f, RunwayMath.BatterSurface(65f, 60f, 2f), 3);
            Assert.Equal(60f, RunwayMath.BatterSurface(65f, 60f, RunwayMath.Margin), 3);
            Assert.Equal(61f, RunwayMath.BatterSurface(65f, 60f, RunwayMath.Margin + 4f), 3);
            Assert.Equal(65f, RunwayMath.BatterSurface(65f, 60f, RunwayMath.Margin + 20f), 3);
            // a hollow is filled the same way
            Assert.Equal(59f, RunwayMath.BatterSurface(55f, 60f, RunwayMath.Margin + 4f), 3);
            Assert.Equal(55f, RunwayMath.BatterSurface(55f, 60f, RunwayMath.Margin + 20f), 3);
            for (var d = 0f; d < 40f; d += 1.5f)
            {
                var once = RunwayMath.BatterSurface(66.3f, 60f, d);
                Assert.Equal(once, RunwayMath.BatterSurface(once, 60f, d), 4);
                Assert.True(once <= 66.3f && once >= 60f);
            }

            Assert.Equal(32f, RunwayMath.BatterReach, 3);   // the deepest cut (8) at 1 in 4
        }
    }
}
