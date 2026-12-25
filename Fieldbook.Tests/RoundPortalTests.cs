using System.Linq;
using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class RoundPortalTests
    {
        [Theory]
        [InlineData(10, false)] // flat ground: the floor block is the ground
        [InlineData(16, false)] // ground level with the ring's top pieces
        [InlineData(17, true)]  // one layer over the ring
        public void Covered_NeedsGroundOverTheRing(int groundTop, bool covered) => Assert.Equal(covered, RoundPortal.Covered(groundTop, 10, 7));

        [Fact]
        public void OpenOnFlatGround_IsOnlyTheFloor()
        {
            var built = from c in Enumerable.Range(0, 7)
                        from r in Enumerable.Range(0, 7)
                        where RoundPortal.StandsOpen(c, r, 7, 7, 0, 0)
                        select r;
            Assert.Equal(Enumerable.Repeat(0, 7), built);
        }

        [Fact]
        public void OpenWalls_FollowEachSide_AndNeverCloseOver()
        {
            Assert.True(RoundPortal.StandsOpen(0, 2, 7, 7, 2, 0));
            Assert.False(RoundPortal.StandsOpen(0, 3, 7, 7, 2, 0));
            Assert.False(RoundPortal.StandsOpen(6, 1, 7, 7, 2, 0));
            Assert.True(RoundPortal.StandsOpen(6, 5, 7, 7, 0, 40));
            Assert.False(RoundPortal.StandsOpen(6, 6, 7, 7, 0, 40));
            Assert.False(RoundPortal.StandsOpen(1, 1, 7, 7, -3, 3));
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
