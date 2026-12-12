using System.Collections.Generic;
using System.Linq;
using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class RunwayMathTests
    {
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
            RunwayMath.Densities(60f, out cell, out pave, out air);        // a whole level: half way up the cell
            Assert.Equal(60, cell);
            Assert.Equal(-64, pave);
            Assert.Equal(64, air);
            RunwayMath.Densities(60.4f, out cell, out pave, out air);      // 60.9: nearly full cell
            Assert.Equal(60, cell);
            Assert.True(pave < -100 && air < 20);
            RunwayMath.Densities(60.6f, out cell, out pave, out air);      // 61.1: into the next cell, which is nearly empty
            Assert.Equal(61, cell);
            Assert.True(pave > -20 && air > 100);
        }
    }
}
