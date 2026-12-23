using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class RoundLevelsTests
    {
        private const int N = 0, E = 1, S = 2, W = 3;

        private static int Bits(params int[] walls)
        {
            var b = 0;
            foreach (var w in walls)
            {
                b |= 1 << w;
            }

            return b;
        }

        [Fact]
        public void TheLadderTakesTheOppositeWallAtEachLevel()
        {
            Assert.Equal(new[] { W, E, W }, RoundLevels.Walls(W, new[] { Bits(), Bits() }));
        }

        [Fact]
        public void NoRunStandsOnAWallWithADoorwayAtEitherEnd()
        {
            // the run between the levels may not use the upper level's doorway (E) nor the lower one's (N)
            Assert.Equal(new[] { W, S, W }, RoundLevels.Walls(W, new[] { Bits(E), Bits(N) }));
        }

        [Fact]
        public void WithADoorwayOnEveryWallTheLadderStaysWhereItIs()
        {
            Assert.Equal(new[] { W, W }, RoundLevels.Walls(W, new[] { Bits(N, E, S, W) }));
        }

        [Fact]
        public void TheTopRunKeepsOffTheFirstLevelsDoorway()
        {
            Assert.Equal(W, RoundLevels.TopWall(W, Bits(E)));
            Assert.Equal(N, RoundLevels.TopWall(W, Bits(W)));
        }

        [Fact]
        public void LaddersAndNichesRoundOneLevel()
        {
            var r = new RoundLevels(W, new[] { 40 }, new[] { Bits(N) }, false);

            Assert.True(r.Ladder(W, 45));
            Assert.False(r.Ladder(E, 45));
            Assert.False(r.Square(43));

            // the chamber's floor: both ladders, the one from below ending here
            Assert.True(r.Ladder(W, 40));
            Assert.True(r.Ladder(E, 40));
            Assert.False(r.Ladder(E, 41));

            // both walls stay recessed the chamber's full height, for the climber's head
            for (var y = 40; y <= 42; y++)
            {
                Assert.True(r.Niche(E, y));
                Assert.True(r.Niche(W, y));
                Assert.False(r.Niche(N, y));
            }

            // the platform: only the ladder from below goes through, the floor under the upward ladder is solid
            Assert.True(r.Square(39));
            Assert.True(r.Ladder(E, 39));
            Assert.False(r.Ladder(W, 39));
            Assert.True(r.Niche(E, 39));
            Assert.False(r.Niche(W, 39));

            Assert.True(r.Ladder(E, 38));
            Assert.False(r.Ladder(W, 38));
        }

        [Fact]
        public void NothingComesUpIntoAChamberAtTheFoot()
        {
            var r = new RoundLevels(W, new[] { 10 }, new[] { Bits(E) }, true);

            Assert.Equal(-1, r.Below(0));
            Assert.True(r.Ladder(W, 10));
            Assert.False(r.Ladder(E, 10));
            Assert.False(r.Ladder(E, 9));
            Assert.False(r.Niche(E, 10));
        }
    }
}
