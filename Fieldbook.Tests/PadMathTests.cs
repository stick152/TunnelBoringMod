using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class PadMathTests
    {
        [Fact]
        public void TheLevelIsTheMiddleOfTheGroundRoundThePad()
        {
            Assert.Equal(40, PadMath.Level(new[] { 38, 46, 40, 39, 41 }, 1));
            Assert.Equal(40, PadMath.Level(new[] { 40, 41 }, 1));
        }

        [Fact]
        public void TheLevelIsNeverBelowTheMinimum()
        {
            Assert.Equal(34, PadMath.Level(new[] { 30, 31, 32 }, 34));
        }

        [Theory]
        [InlineData(50, 0, 40)] // a hilltop on the pad is cut off
        [InlineData(33, 4, 40)] // a dip on the pad is filled
        [InlineData(50, 5, 41)] // the slope starts a metre out
        [InlineData(30, 7, 37)]
        [InlineData(50, 8, 44)]
        [InlineData(42, 8, 42)] // ground already inside the slope stays
        public void ColumnsAreShapedToThePadAndItsSlope(int ground, int distance, int expected)
        {
            Assert.Equal(expected, PadMath.Target(ground, 40, distance));
        }
    }
}
