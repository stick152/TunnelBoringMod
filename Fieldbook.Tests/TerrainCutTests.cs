using System;
using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class TerrainCutTests
    {
        [Fact]
        public void LoweredSurfaceReadsBackAtTheHeightAsked()
        {
            for (var i = 0; i <= 200; i++)
            {
                var height = 60 + i / 100.0;
                TerrainCut.Lower(height, out var y, out var solid, out var density);
                var got = solid
                    ? TerrainCut.Surface(y, density, TerrainCut.Air)
                    : TerrainCut.Surface(y - 1, TerrainCut.Full, density);
                Assert.True(Math.Abs(got - height) < 0.01, $"asked {height}, got {got}");
                Assert.Equal(solid, density < 0);
            }
        }

        [Fact]
        public void ALowerHeightIsNeverMoreGround()
        {
            var last = double.MinValue;
            for (var i = 0; i <= 300; i++)
            {
                TerrainCut.Lower(10 + i / 100.0, out var y, out var solid, out var density);
                var got = solid ? TerrainCut.Surface(y, density, TerrainCut.Air) : TerrainCut.Surface(y - 1, TerrainCut.Full, density);
                Assert.True(got >= last - 0.001);
                last = got;
            }
        }
    }
}
