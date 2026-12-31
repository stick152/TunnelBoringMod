using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class TruckBedTests
    {
        [Fact]
        public void A_pallet_a_little_off_is_put_straight_and_one_far_off_is_not()
        {
            Assert.True(TruckBed.Place(0.6, -1.0, out var x, out var z));
            Assert.Equal(TruckBed.MaxX, x);
            Assert.Equal(-1.0, z);
            Assert.False(TruckBed.Place(0.9, -1.0, out _, out _));
            Assert.False(TruckBed.Place(0.0, -2.8, out _, out _));
        }

        [Fact]
        public void The_bed_takes_two_across_and_three_deep()
        {
            double[] across = { -0.5, 0.5 }, deep = { -2.3, -1.3, -0.3 };
            foreach (var x in across)
            foreach (var z in deep)
            {
                Assert.True(TruckBed.Place(x, z, out _, out _));
                foreach (var ox in across)
                foreach (var oz in deep)
                {
                    Assert.Equal(x == ox && z == oz, TruckBed.Overlaps(x, z, ox, oz));
                }
            }
        }

        [Fact]
        public void The_trucks_business_reaches_past_the_bed_so_nothing_is_built_into_it()
        {
            Assert.True(TruckBed.Near(1.2, -1.0));
            Assert.True(TruckBed.Near(0, -3.0));
            Assert.False(TruckBed.Near(2.0, -1.0));
        }
    }
}
