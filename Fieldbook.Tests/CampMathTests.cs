using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class CampMathTests
    {
        [Fact]
        public void HeadingsSnapToQuarterTurns()
        {
            Assert.Equal(0, CampMath.Quarter(10f));
            Assert.Equal(1, CampMath.Quarter(80f));
            Assert.Equal(0, CampMath.Quarter(350f));
            Assert.Equal(3, CampMath.Quarter(-90f));
        }

        [Fact]
        public void AcrossIsToTheRightOfTheHeading()
        {
            CampMath.Offset(0, 1, 2, 3, out var x, out var z);   // heading +z: right is +x
            Assert.Equal((3, 2), (x, z));
            CampMath.Offset(1, 1, 2, 3, out x, out z);           // heading +x: right is -z
            Assert.Equal((2, -3), (x, z));
            CampMath.Offset(0, -1, 0, 3, out x, out z);
            Assert.Equal((-3, 0), (x, z));
        }

        [Fact]
        public void EveryItemStandsOnTheCheckedGround()
        {
            foreach (var item in CampMath.Layout)
            {
                Assert.InRange(item.Along, CampMath.AlongMin, CampMath.AlongMax);
                Assert.InRange(item.Across, CampMath.AcrossMin, CampMath.AcrossMax);
            }

            Assert.Equal(CampMath.Kind.Truck, CampMath.Layout[0].Kind);
        }

        [Fact]
        public void SpotsStartBehindAndBesideTheStripAndStayOffIt()
        {
            var spots = CampMath.Spots(14f);
            Assert.Equal(-8f, spots[0].Along);
            Assert.Equal(12f, spots[0].Across);
            foreach (var s in spots)
            {
                Assert.True(System.Math.Abs(s.Across) + CampMath.AcrossMin >= 14f / 2f + CampMath.Gap);
            }
        }

        [Fact]
        public void DistanceIsToTheSegmentNotTheLine()
        {
            Assert.Equal(3f, CampMath.Distance(3f, 5f, 0f, 0f, 0f, 10f), 3);
            Assert.Equal(5f, CampMath.Distance(3f, 14f, 0f, 0f, 0f, 10f), 3);
            Assert.Equal(5f, CampMath.Distance(3f, 4f, 0f, 0f, 0f, 0f), 3);
        }

        [Fact]
        public void ACrateHoldingTheItemComesBeforeTheTruck()
        {
            Assert.Equal(new[] { 2, 0, 1 }, CampMath.PutOrder(new[] { false, false, true }));
            Assert.Equal(new[] { 2, 0, 1 }, CampMath.PutOrder(new[] { true, false, true }));
        }

        [Fact]
        public void ANewItemGoesToTheTruckFirst()
        {
            Assert.Equal(new[] { 0, 1, 2 }, CampMath.PutOrder(new[] { false, false, false }));
            Assert.Equal(new[] { 0 }, CampMath.PutOrder(new[] { false }));
        }
    }
}
