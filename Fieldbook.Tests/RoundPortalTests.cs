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
    }
}
