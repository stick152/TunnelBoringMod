using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class ObstructionTests
    {
        [Fact]
        public void TallTreesObstructInThePatternAndLanesOnly()
        {
            Assert.True(ObstacleMath.Obstructs(100f, 100f, 20f, 20f, 300f, 20f));    // beside the strip, over the safe height
            Assert.False(ObstacleMath.Obstructs(100f, 100f, 14f, 14f, 300f, 20f));   // beside it, under
            Assert.True(ObstacleMath.Obstructs(-20f, 0f, 8f, 8f, 300f, 20f));        // short, but right in the approach
            Assert.False(ObstacleMath.Obstructs(-20f, 0f, 8f, 3f, 300f, 20f));       // a shrub on rising ground
            Assert.False(ObstacleMath.Obstructs(100f, 200f, 40f, 30f, 300f, 20f));   // outside everything
        }

        [Theory]
        [InlineData(30f)]
        [InlineData(300f)]
        [InlineData(1000f)]
        public void TheTilesCoverEverythingThatCanObstruct(float length)
        {
            var tiles = ObstacleMath.Tiles(length);
            for (var along = -260f; along <= length + 260f; along += 3.7f)
            {
                for (var across = -160f; across <= 160f; across += 3.3f)
                {
                    if (ObstacleMath.Obstructs(along, across, 60f, 30f, length, 30f))
                    {
                        Assert.Contains(tiles, t => along >= t.Along0 - 0.01f && along <= t.Along1 + 0.01f && System.Math.Abs(across - t.Across) <= t.Width / 2f + 0.01f);
                    }
                }
            }
        }
    }
}
