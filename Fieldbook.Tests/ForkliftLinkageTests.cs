using TunnelBoringMod;
using Xunit;
using L = TunnelBoringMod.ForkliftLinkage;

namespace Fieldbook.Tests
{
    public class ForkliftLinkageTests
    {
        [Fact]
        public void The_tines_stay_on_the_crossbar()
        {
            Assert.Equal(L.SpreadMin, L.Spread(0));
            Assert.Equal(L.SpreadMax, L.Spread(2));
            Assert.Equal(L.SpreadStart, L.Spread(L.SpreadStart));
        }

        [Fact]
        public void TheInnerStageWaitsForTheCarriageThenKeepsAHoldInTheOuterRails()
        {
            Assert.Equal(0, L.InnerRise(L.FreeLift), 6);
            Assert.Equal(L.LiftTop - L.FreeLift, L.InnerRise(L.LiftTop), 6);
            Assert.True(L.InnerRise(L.LiftTop) < 1.66 - 0.25);   // the rails are 1.66 m long
        }

        [Theory]
        [InlineData("palletBagConcreteBaseFull", true)]
        [InlineData("palletBrownBoxesBase", true)]
        [InlineData("palletCompressedCardboard", true)]
        [InlineData("palletBrownBoxesTile", false)]
        [InlineData("palletEmpty", false)]
        [InlineData("palletBricksBaseRandomHelper", false)]
        public void OnlyPalletsWithGoodsOnThemArePickedUp(string block, bool taken) => Assert.Equal(taken, L.IsLoadedPallet(block));

        [Fact]
        public void UprightIsAsModelled()
        {
            L.Cylinder(0, out var length, out var turn);
            Assert.Equal(L.Modelled, length, 6);
            Assert.Equal(0, turn, 6);
        }

        [Fact]
        public void TippingForwardMovesTheTopForwardAndDrawsTheRodsOut()
        {
            L.Tip(L.PivotZ, 1.8, L.TiltForward, out var z, out _);
            Assert.True(z > L.PivotZ);
            L.Cylinder(L.TiltForward, out var length, out _);
            Assert.True(length > L.Modelled);
        }

        [Fact]
        public void TippingBackDrawsTheRodsInButNotPastTheirBarrels()
        {
            L.Cylinder(L.TiltBack, out var length, out _);
            Assert.True(length < L.Modelled);
            Assert.True(length > L.Barrel);
        }
    }
}
