using TunnelBoringMod;
using Xunit;
using L = TunnelBoringMod.ForkliftLinkage;

namespace Fieldbook.Tests
{
    public class ForkliftLinkageTests
    {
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
