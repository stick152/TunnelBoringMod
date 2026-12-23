using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class ShaftTorchMathTests
    {
        [Fact]
        public void EveryTwelveDownAShaftWithNoChambers()
        {
            Assert.Equal(new[] { 49, 37, 25, 13 }, ShaftTorchMath.Between(10, 60, new int[0], 12));
        }

        [Fact]
        public void OffOrShortShaftGetsNone()
        {
            Assert.Empty(ShaftTorchMath.Between(10, 60, new int[0], 0));
            Assert.Empty(ShaftTorchMath.Between(50, 60, new int[0], 12));
        }

        [Fact]
        public void CountsAgainFromAChamberTorchAndKeepsClearOfIt()
        {
            // from the lid 49, then 37 is only 2 above the chamber torch at 35; from 35: 23, 11
            Assert.Equal(new[] { 49, 23, 11 }, ShaftTorchMath.Between(10, 60, new[] { 35 }, 12));
        }

        [Fact]
        public void CloseChambersNeedNothingBetween()
        {
            Assert.Empty(ShaftTorchMath.Between(40, 60, new[] { 51, 42 }, 12));
        }
    }
}
