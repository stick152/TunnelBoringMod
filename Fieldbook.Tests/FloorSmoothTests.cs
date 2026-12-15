using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class FloorSmoothTests
    {
        [Theory]
        [InlineData(0.0)]
        [InlineData(0.1)]
        [InlineData(0.25)]
        [InlineData(0.5)]
        [InlineData(0.75)]
        [InlineData(0.9)]
        [InlineData(1.0)]
        public void SurfaceMatchesRequestedHeight(double s)
        {
            var d = FloorSmoothMath.DensityAbove(s, out var solid);
            Assert.Equal(solid, d < 0);
            Assert.InRange(FloorSmoothMath.SurfaceHeight(FloorSmoothMath.Solid, d), s - 0.02, s + 0.02);
        }

        [Fact]
        public void FlatFloorIsAir()
        {
            var d = FloorSmoothMath.DensityAbove(0, out var solid);
            Assert.False(solid);
            Assert.Equal(FloorSmoothMath.Air, d);
        }

        [Fact]
        public void RampIsMonotonic()
        {
            var last = -1.0;
            for (var i = 0; i < 8; i++)
            {
                var h = FloorSmoothMath.SurfaceHeight(FloorSmoothMath.Solid, FloorSmoothMath.DensityAbove(FloorSmoothMath.ColumnHeight(i, 8, 1.0), out _));
                Assert.True(h > last);
                last = h;
            }
        }
        [Theory]
        [InlineData(0.1)]
        [InlineData(0.25)]
        [InlineData(0.5)]
        [InlineData(0.6)]
        [InlineData(0.75)]
        [InlineData(0.9)]
        [InlineData(1.0)]
        public void CeilingDropMatchesRequestedHeight(double s)
        {
            var d = FloorSmoothMath.DensityLowered(s, out var solid);
            Assert.Equal(solid, d < 0);
            Assert.InRange(FloorSmoothMath.SurfaceDrop(d), s - 0.02, s + 0.02);
        }
    }
}
