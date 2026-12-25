using System;
using System.Linq;
using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class HeatShadeMathTests
    {
        private static Func<int, int, int, double> WallAt(int wall, double passes)
        {
            return (x, y, z) => x == wall ? passes : 1;
        }

        [Fact]
        public void AWallBetweenShades()
        {
            Assert.Equal(0, HeatShadeMath.Through(0.5, 1.5, 0.5, 5.5, 1.5, 0.5, WallAt(3, 0)));
            Assert.Equal(1, HeatShadeMath.Through(0.5, 1.5, 0.5, 5.5, 1.5, 0.5, WallAt(9, 0)));
            Assert.Equal(HeatShadeMath.Glass, HeatShadeMath.Through(5.5, 1.5, 0.5, 0.5, 1.5, 0.5, WallAt(3, HeatShadeMath.Glass)), 6);
        }

        [Fact]
        public void TheEndsAndCloseNeighboursAreNotShade()
        {
            Assert.Equal(1, HeatShadeMath.Through(0.5, 1.5, 0.5, 5.5, 1.5, 0.5, (x, y, z) => x == 0 || x == 5 ? 0 : 1));
            Assert.Equal(1, HeatShadeMath.Through(0.5, 1.5, 0.5, 1.5, 1.5, 1.5, (x, y, z) => 0));
        }

        [Fact]
        public void OnlyTheBlocksOnTheLineCount()
        {
            // Over a two-high wall: rising from 0.5 to 10.5, the line is above height 3 when it gets to x = 5.
            Assert.Equal(1, HeatShadeMath.Through(0.5, 0.5, 0.5, 10.5, 10.5, 0.5, (x, y, z) => x == 5 && y < 3 ? 0 : 1));
            // A floor between storeys.
            Assert.Equal(0, HeatShadeMath.Through(0.5, 0.5, 0.5, 1.5, 6.5, 0.5, (x, y, z) => y == 3 ? 0 : 1));
        }

        [Fact]
        public void AThinPlateCountsOnlyWhereItIsHit()
        {
            Assert.True(HeatShadeMath.Crosses(0, 0.5, 0.5, 4, 0.5, 0.5, 2.9, 0, 0, 3, 1, 1));
            Assert.False(HeatShadeMath.Crosses(0, 0.5, 0.5, 4, 0.5, 0.5, 2, 0.9, 0, 3, 1, 1));    // a plate along the ceiling
            Assert.False(HeatShadeMath.Crosses(0, 0.5, 0.5, 2, 0.5, 0.5, 2.9, 0, 0, 3, 1, 1));    // stops short
        }

        [Fact]
        public void ThunderCracksAtOnceAndAtFullScale()
        {
            var clap = ThunderMath.Crack(7);
            Assert.True(clap.All(s => Math.Abs(s) <= 1));
            Assert.True(clap.Take(ThunderMath.Rate / 100).Max(s => Math.Abs(s)) > 0.9f);
            Assert.True(Math.Abs(clap[clap.Length - 1]) < 0.01f);
            Assert.InRange(ThunderMath.Delay(34.3f), 0.099f, 0.101f);
        }
    }
}
