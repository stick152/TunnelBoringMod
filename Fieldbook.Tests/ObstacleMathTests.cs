using System.Collections.Generic;
using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class ObstacleMathTests
    {
        [Fact]
        public void CeilingIsZeroNearTheEndAndRisesWithTheLowerSurface()
        {
            char s;
            Assert.Equal(0f, ObstacleMath.Ceiling(0f, 100f, out s)); // 8 m in on a 0.12 path is under the 4 m clearance
            Assert.Equal('A', s);
            var c50 = ObstacleMath.Ceiling(50f, 100f, out s);
            Assert.Equal(GyroMath.GlideHeight(58f) - 4f, c50, 2);
            var far = ObstacleMath.Ceiling(300f, 100f, out s);
            Assert.Equal('D', s); // beyond about 256 m the climb surface is lower than the steep part of the glide path
            Assert.Equal((100f - 50f + 300f) * 0.2f - 4f, far, 2);
        }

        [Fact]
        public void CeilingNeverRisesAboveEitherSurface()
        {
            char s;
            for (var d = 0f; d <= 250f; d += 10f)
            {
                var c = ObstacleMath.Ceiling(d, 80f, out s);
                Assert.True(c <= GyroMath.GlideHeight(d + 8f) - 4f + 0.001f || c == 0f);
                Assert.True(c >= 0f);
            }
        }

        [Fact]
        public void LaneWidensAndStops()
        {
            Assert.Equal(10f / 2f + 6f, ObstacleMath.HalfWidth(10f, 0f), 3);
            Assert.Equal(10f / 2f + 6f + 10f, ObstacleMath.HalfWidth(10f, 100f), 3);
            Assert.Equal(35f, ObstacleMath.HalfWidth(10f, 1000f), 3);
        }

        [Fact]
        public void EachTreeTopIsOneObstacleEvenWhenTheTallerHasTheSmallerExcess()
        {
            var cells = new List<ObstacleMath.Cell>
            {
                new ObstacleMath.Cell { X = 100, Z = 100, Out = 60, Height = 12, Excess = 3 },
                new ObstacleMath.Cell { X = 102, Z = 101, Out = 61, Height = 15, Excess = 6 },  // the same tree's crown: one obstacle with the cell above
                new ObstacleMath.Cell { X = 107, Z = 100, Out = 70, Height = 18, Excess = 2 },  // a taller tree beside it, further out so a smaller excess: still its own
                new ObstacleMath.Cell { X = 140, Z = 100, Out = 30, Height = 9, Excess = 5 },
            };
            var g = ObstacleMath.Group(cells);
            Assert.Equal(3, g.Count);
            Assert.Equal(30f, g[0].Out); // nearest the end first
            Assert.Equal(15f, g[1].Height);
            Assert.Equal(2, g[1].Columns);
            Assert.Equal(18f, g[2].Height);
        }

        [Fact]
        public void NoCellsNoObstacles()
        {
            Assert.Empty(ObstacleMath.Group(new List<ObstacleMath.Cell>()));
        }

        [Fact]
        public void TheTouchdownPointMovesInUntilTheGlidePathClearsTheTrees()
        {
            Assert.Equal(0f, ObstacleMath.Displacement(new List<ObstacleMath.Obstacle>()));
            // a 13 m tree 98 m out: the path must be 17 m up there, which is 116.7 m from the touchdown point, so 10.7 m in, rounded up to 15
            var tree = new ObstacleMath.Obstacle { Out = 98f, Height = 13f, Stand = 13f };
            Assert.Equal(15f, ObstacleMath.Displacement(new[] { tree }));
            // shrubs do not move it
            Assert.Equal(0f, ObstacleMath.Displacement(new[] { new ObstacleMath.Obstacle { Out = 10f, Height = 3f, Stand = 3f } }));
            // a tall pine near the end would need more than the cap: the cap
            Assert.Equal(30f, ObstacleMath.Displacement(new[] { new ObstacleMath.Obstacle { Out = 60f, Height = 20f, Stand = 20f } }));
            // and the path really does clear the tree once moved in
            Assert.True(GyroMath.GlideHeight(98f + 8f + 15f) >= 13f + ObstacleMath.Clearance);
        }
    }
}
