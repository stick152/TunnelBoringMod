using System.Collections.Generic;
using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class PlacementBonusTests
    {
        private static List<GateMath.Spot> Spots()
        {
            return GateMath.StationSpots(0f, 0f, 100f, 0f, 40f); // 0, 33.3, 66.7, 100
        }

        [Fact]
        public void NearestSpotAndItsDistance()
        {
            float d;
            var i = PlacementBonus.Nearest(Spots(), 35f, 3f, 20f, out d);
            Assert.Equal(1, i);
            Assert.Equal(PlacementBonus.Distance(33.3333f, 0f, 35f, 3f), d, 3);
        }

        [Fact]
        public void NothingNearEnoughIsNoSpot()
        {
            float d;
            Assert.Equal(-1, PlacementBonus.Nearest(Spots(), 50f, 40f, 20f, out d));
        }

        [Fact]
        public void TheRollIsStableAndInRange()
        {
            var a = PlacementBonus.Roll("plan1:3", 1234);
            Assert.Equal(a, PlacementBonus.Roll("plan1:3", 1234));
            Assert.InRange(a, 0.0, 0.999999999);
            Assert.NotEqual(a, PlacementBonus.Roll("plan1:4", 1234));
            Assert.NotEqual(a, PlacementBonus.Roll("plan1:3", 1235));
        }

        [Fact]
        public void NoChanceNeverHitsAndFullChanceAlwaysDoes()
        {
            for (var i = 0; i < 500; i++)
            {
                Assert.False(PlacementBonus.Hit(PlacementBonus.Key("p", i), 7, 0f));
                Assert.True(PlacementBonus.Hit(PlacementBonus.Key("p", i), 7, 100f));
            }
        }

        [Fact]
        public void TenPercentHitsAboutTenPercent()
        {
            var hits = 0;
            for (var i = 0; i < 20000; i++)
            {
                if (PlacementBonus.Hit(PlacementBonus.Key("plan", i), 99, 10f))
                {
                    hits++;
                }
            }

            Assert.InRange(hits, 1800, 2200);
        }
    }
}
