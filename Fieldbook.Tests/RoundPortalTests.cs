using System.Linq;
using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class RoundPortalTests
    {
        [Theory]
        [InlineData(10, false)] // flat ground: the floor block is the ground
        [InlineData(17, false)] // one layer over the ring
        [InlineData(18, true)]  // two
        public void Covered_NeedsTwoLayersOverTheRing(int groundTop, bool covered) => Assert.Equal(covered, RoundPortal.Covered(groundTop, 10, 7));

        [Fact]
        public void Inside_RunsFromTheFirstCoveredSliceToTheLast_BridgingShortDips()
        {
            bool Covered(int s) => s >= 0 && s <= 5 || s >= 12 && s <= 20 || s >= 60;
            Assert.False(RoundPortal.Inside(Covered, -1));
            Assert.True(RoundPortal.Inside(Covered, 0));
            Assert.True(RoundPortal.Inside(Covered, 9));   // dip of 6
            Assert.False(RoundPortal.Inside(Covered, 21)); // 39 m of open ground
            Assert.False(RoundPortal.Inside(Covered, 40));
        }

        [Fact]
        public void Apron_WidensOneColumnEachSideEveryTwoMetres()
        {
            Assert.Equal(new[] { 0, 0, 1, 1, 5 }, new[] { 0, 1, 2, 3, 10 }.Select(RoundPortal.Flare));
        }

        [Fact]
        public void Headwall_FramesTheMouth()
        {
            var cells = RoundPortal.Headwall(7, 7).ToList();
            Assert.Equal(cells.Count, cells.Distinct().Count());
            Assert.Equal(8 + 8 + 7 + 2, cells.Count);
            Assert.All(cells, p => Assert.True(p.Key == -1 || p.Key == 7 || p.Value == 7 || p.Value == 6 && (p.Key == 0 || p.Key == 6)));
        }

        [Fact]
        public void WallTopIsLevelAtTheTallestGround()
        {
            // Half width 3: ground rises to 11 left of centre and dips to 8 elsewhere.
            RoundPortal.Wall(x => x == -2 ? 11 : 8, 3, 7, out var left, out var right, out var top);
            Assert.Equal(11, top);
            Assert.Equal(11, left);  // beyond 8 is the last column whose ground reaches the bank
            Assert.Equal(11, right);
        }

        [Fact]
        public void WallCarriesAcrossShortDipsOnly()
        {
            RoundPortal.Wall(x => x == 6 || x == 7 ? -1 : x > 9 ? -1 : 10, 3, 7, out _, out var across, out _);
            Assert.Equal(9, across);
            RoundPortal.Wall(x => x >= 6 && x <= 8 ? -1 : 10, 3, 7, out _, out var stopped, out _);
            Assert.Equal(5, stopped);
        }

        [Fact]
        public void WallNeverDropsBelowTheHeadwall()
        {
            RoundPortal.Wall(x => -1, 3, 7, out var left, out var right, out var top);
            Assert.Equal(7, top);
            Assert.Equal(4, left);
            Assert.Equal(4, right);
        }
    }
}
