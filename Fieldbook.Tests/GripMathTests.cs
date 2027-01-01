using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class GripMathTests
    {
        [Theory]
        [InlineData(-10, GripMath.Grip.Firm)]
        [InlineData(-7, GripMath.Grip.Firm)]
        [InlineData(-2, GripMath.Grip.Loose)]
        [InlineData(6, GripMath.Grip.Gone)]
        public void OpeningALittleLoosensAndOpeningWideDrops(double jaws, object grip)
        {
            Assert.Equal((GripMath.Grip)grip, GripMath.Of(jaws, -10, 20));
        }

        [Theory]
        [InlineData(-22)]
        [InlineData(5)]
        [InlineData(19)]
        public void FullyOpenAlwaysLetsGo(double grippedAt)
        {
            var met = GripMath.Met(grippedAt, 20);
            Assert.Equal(GripMath.Grip.Gone, GripMath.Of(20, met, 20));
            Assert.Equal(GripMath.Grip.Firm, GripMath.Of(met, met, 20));
        }
    }
}
