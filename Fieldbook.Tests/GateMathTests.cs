using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class GateMathTests
    {
        // a ring 8 m in radius at (100, 50, 200) facing north (+Z)
        private static GateMath.Gate Ring()
        {
            float nx, nz;
            GateMath.Facing(0f, out nx, out nz);
            return new GateMath.Gate { X = 100f, Y = 50f, Z = 200f, NX = nx, NZ = nz, Radius = 8f, Ring = true };
        }

        [Fact]
        public void FlyingThroughTheMiddleIsPassedForward()
        {
            float off; bool fwd;
            Assert.True(GateMath.CrossedRing(Ring(), 100f, 50f, 190f, 100f, 50f, 210f, out off, out fwd));
            Assert.Equal(0f, off, 3);
            Assert.True(fwd);
        }

        [Fact]
        public void TheWrongWayStillCountsButIsReported()
        {
            float off; bool fwd;
            Assert.True(GateMath.CrossedRing(Ring(), 100f, 50f, 210f, 100f, 50f, 190f, out off, out fwd));
            Assert.False(fwd);
        }

        [Fact]
        public void OutsideTheRadiusIsAMiss()
        {
            float off; bool fwd;
            Assert.False(GateMath.CrossedRing(Ring(), 100f, 70f, 190f, 100f, 70f, 210f, out off, out fwd));
            Assert.False(GateMath.CrossedRing(Ring(), 112f, 50f, 190f, 112f, 50f, 210f, out off, out fwd));
        }

        [Fact]
        public void AMoveShortOfThePlaneIsNotAPass()
        {
            float off; bool fwd;
            Assert.False(GateMath.CrossedRing(Ring(), 100f, 50f, 180f, 100f, 50f, 195f, out off, out fwd));
        }

        [Fact]
        public void ADiagonalCrossingReportsItsOffset()
        {
            float off; bool fwd;
            // from (96, 46, 190) to (104, 54, 210): halfway in z is at 200, x = 100, y = 50 -> dead centre
            Assert.True(GateMath.CrossedRing(Ring(), 96f, 46f, 190f, 104f, 54f, 210f, out off, out fwd));
            Assert.Equal(0f, off, 3);
            // from (100, 53, 190) to (100, 53, 210): 3 m above the centre
            Assert.True(GateMath.CrossedRing(Ring(), 100f, 53f, 190f, 100f, 53f, 210f, out off, out fwd));
            Assert.Equal(3f, off, 3);
        }

        [Fact]
        public void GroundMarkerWantsTheFeetInsideTheCylinder()
        {
            var g = new GateMath.Gate { X = 10f, Y = 64f, Z = 10f, Radius = 2.5f };
            Assert.True(GateMath.InsideGround(g, 11f, 64f, 11f));
            Assert.False(GateMath.InsideGround(g, 14f, 64f, 10f));
            Assert.False(GateMath.InsideGround(g, 10f, 80f, 10f));  // flying far over it
            Assert.True(GateMath.InsideGround(g, 10f, 65f, 10f));
        }

        [Fact]
        public void AChainRunsTheLengthOfTheSinglePassAndFacesAlongIt()
        {
            // START (0,0) to END (0,200) due north, one pass: 40 m margin each end, 280 m of path
            var area = new SurveyCorridor(0.0, 0.0, 0.0, 200.0, 60, 0);
            var chain = GateMath.Chain(area, 70f);
            Assert.Equal(5, chain.Count);            // 0, 70, 140, 210 and the end at 280
            Assert.Equal(-40f, chain[0].Z, 1);
            Assert.Equal(240f, chain[chain.Count - 1].Z, 1);
            foreach (var g in chain)
            {
                Assert.Equal(0f, g.NX, 3);
                Assert.Equal(1f, g.NZ, 3);
            }
        }

        [Fact]
        public void AChainOnACorridorTurnsBackOnTheSecondPass()
        {
            var area = new SurveyCorridor(0.0, 0.0, 0.0, 200.0, 60, 1);
            var chain = GateMath.Chain(area, 50f);
            Assert.True(chain.Count > 8);
            Assert.True(chain.Exists(g => g.NZ > 0.9f));
            Assert.True(chain.Exists(g => g.NZ < -0.9f));
        }
    
        [Fact]
        public void ACarriedOnChainStartsWhereTheFlightPicksUp()
        {
            var area = new SurveyCorridor(0.0, 0.0, 0.0, 200.0, 60, 0); // 280 m of path, from z -40
            var chain = GateMath.Chain(area, 70f, 150.0);
            Assert.Equal(3, chain.Count);            // 150, 220 and the end at 280
            Assert.Equal(110f, chain[0].Z, 1);
            Assert.Equal(240f, chain[chain.Count - 1].Z, 1);
        }

        [Fact]
        public void StationSpacingIsTheDiameterLessTheOverlap()
        {
            Assert.Equal(36f, GateMath.StationSpacing(24f, 0.25f), 3);
            Assert.Equal(48f, GateMath.StationSpacing(24f, 0f), 3);
            Assert.Equal(4.8f, GateMath.StationSpacing(24f, 5f), 3); // overlap is capped at 0.9
        }

        [Fact]
        public void StationSpotsRunFromStartToEndNoFurtherApartThanAsked()
        {
            var spots = GateMath.StationSpots(0f, 0f, 0f, 100f, 36f);
            Assert.Equal(4, spots.Count);                  // 100 / 36 -> 3 gaps of 33.3 m
            Assert.Equal(0f, spots[0].Z, 3);
            Assert.Equal(100f, spots[3].Z, 3);
            Assert.Equal(100f / 3f, spots[1].Z - spots[0].Z, 3);
            Assert.Equal(1f, spots[0].NZ, 3);
        }

        [Theory]
        [InlineData(40f, 24f)]
        [InlineData(40f, 16f)]
        [InlineData(60f, 30f)]
        public void SiteSpotsCoverTheDisc(float radius, float reach)
        {
            var spots = GateMath.SiteSpots(100f, -50f, radius, reach);
            Assert.True(GateMath.SiteCover(spots, 100f, -50f, radius, reach) >= 0.97, radius + "/" + reach + " with " + spots.Count);
        }

        [Fact]
        public void ABigEnoughStationReadsASiteFromOneSpot()
        {
            Assert.Single(GateMath.SiteSpots(0f, 0f, 20f, 24f));
        }

        [Fact]
        public void AZeroLengthLineGivesOneStationSpot()
        {
            Assert.Single(GateMath.StationSpots(5f, 5f, 5f, 5f, 36f));
        }
}
}
