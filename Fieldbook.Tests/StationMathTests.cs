using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class StationMathTests
    {
        [Fact]
        public void CapacityFollowsQuality()
        {
            Assert.Equal(5000f, StationMath.Capacity(1), 3);
            Assert.Equal(10000f, StationMath.Capacity(6), 3);
            Assert.Equal(5000f, StationMath.Capacity(0), 3);
            Assert.Equal(10000f, StationMath.Capacity(9), 3);
        }

        [Fact]
        public void ReadTimeFallsWithTier()
        {
            Assert.Equal(60f, StationMath.ReadSeconds(1), 3);
            Assert.Equal(44f, StationMath.ReadSeconds(3), 3);
            Assert.Equal(20f, StationMath.ReadSeconds(6), 3);
            Assert.Equal(60f, StationMath.ReadSeconds(0), 3);
            Assert.Equal(20f, StationMath.ReadSeconds(9), 3);
        }

        [Fact]
        public void ReadsPerCharge()
        {
            Assert.Equal(20, StationMath.Reads(1));
            Assert.Equal(40, StationMath.Reads(6));
        }

        [Fact]
        public void ARunningReadDrainsExactlyOneReadCost()
        {
            var used = 0f;
            for (var i = 0; i < 200; i++)
            {
                used = StationMath.Drain(used, 5000f, 0.1f, 20f);
            }

            Assert.Equal(StationMath.ReadCost, used, 2);
        }

        [Fact]
        public void CannotStartWithLessThanAReadLeft()
        {
            Assert.True(StationMath.CanStart(4750f, 5000f));
            Assert.False(StationMath.CanStart(4751f, 5000f));
        }

        [Fact]
        public void DrainStopsAtTheCapacityAndIsFlat()
        {
            var used = StationMath.Drain(4990f, 5000f, 20f, 20f);
            Assert.Equal(5000f, used, 3);
            Assert.True(StationMath.Flat(used, 5000f));
            Assert.Equal(0f, StationMath.Level(used, 5000f), 3);
        }
    }
}
