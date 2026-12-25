using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class HeatMathTests
    {
        [Fact]
        public void TheMeasuredFiguresHold()
        {
            // NIST: a dry fir a little over 4 m peaks near 9 MW.
            Assert.InRange(HeatMath.ConiferPeak(4.2), 7000, 11000);

            // Dry wood does not light below about 10-13 kW/m2.
            Assert.True(double.IsPositiveInfinity(HeatMath.SecondsToLight(HeatMath.Timber, 12)));

            // SFPE: severe pain at 5 kW/m2 after about 9 s, third-degree burns after about 2 minutes.
            Assert.InRange(HeatMath.Harm(5, 9) * 16.7, 1.0, 1.6);
            Assert.InRange(HeatMath.Harm(5, 118), 0.9, 1.1);
            Assert.Equal(0, HeatMath.Harm(2.5, 600));
        }

        private static double Seconds(HeatMath.Material to, double sourceKw, double metres)
        {
            return HeatMath.SecondsToLight(to, HeatMath.Flux(sourceKw, metres));
        }

        [Fact]
        public void ConifersPassItQuicklyNearAndNotAtAllFar()
        {
            var tall = HeatMath.ConiferPeak(20);
            Assert.True(Seconds(HeatMath.ConiferCrown, tall, 6) < 5);
            Assert.True(Seconds(HeatMath.ConiferCrown, tall, 10) < 20);
            Assert.True(double.IsPositiveInfinity(Seconds(HeatMath.ConiferCrown, tall, 20)));
            Assert.True(double.IsPositiveInfinity(Seconds(HeatMath.ConiferCrown, HeatMath.ConiferPeak(4), 8)));
        }

        [Fact]
        public void AnOakTrunkTakesAVeryLargeFire()
        {
            var tall = HeatMath.ConiferPeak(20);
            Assert.True(Seconds(HeatMath.Trunk, tall, 10) > 120);
            var close = HeatMath.Flux(tall, 6);
            Assert.InRange(HeatMath.SecondsToLight(HeatMath.Trunk, close), 20, 90);
            Assert.True(HeatMath.SecondsToLight(HeatMath.Trunk, 2 * close) < 10);
        }

        [Fact]
        public void AHouseAlightTakesANearbyTreeButASofaDoesNot()
        {
            var house = 100 * HeatMath.TimberBlock;     // 25 MW
            Assert.True(Seconds(HeatMath.ConiferCrown, house, 6) < 30);
            Assert.True(double.IsPositiveInfinity(Seconds(HeatMath.ConiferCrown, HeatMath.ClothBlock * 3, 4)));
        }

        [Fact]
        public void APowerCurveRisesHoldsAndDies()
        {
            Assert.Equal(0, HeatMath.Curve(0, 50, 8));
            Assert.True(HeatMath.Curve(2, 50, 8) < 0.1);
            Assert.Equal(1, HeatMath.Curve(20, 50, 8), 6);
            Assert.InRange(HeatMath.Curve(45, 50, 8), 0.2, 0.5);
            Assert.Equal(0, HeatMath.Curve(50, 50, 8));
        }

        [Fact]
        public void LongBurningFollowsTheGameClock()
        {
            // A four hour trunk in a game day of 60 minutes: ten minutes.
            Assert.Equal(600, HeatMath.OnGameClock(HeatMath.SmoulderHours(20), 60), 6);
            Assert.Equal(1200, HeatMath.OnGameClock(4, 120), 6);
            Assert.Equal(0, HeatMath.SmoulderHours(5));
        }

        [Fact]
        public void AFenceFireAgainstABigTankIsNotEnoughButAWallIs()
        {
            // Three fence blocks alight against it, two metres or so from its middle.
            var fence = HeatMath.VesselFlux(3 * HeatMath.Flux(HeatMath.TimberBlock, 2), 3 * HeatMath.TimberBlock, true);
            Assert.True(fence < HeatMath.PressurisedThreshold);

            // Thirty blocks of a building, a few metres off.
            var wall = HeatMath.VesselFlux(30 * HeatMath.Flux(HeatMath.TimberBlock, 4), 30 * HeatMath.TimberBlock, true);
            Assert.True(wall > HeatMath.PressurisedThreshold);

            // The same fence does for a fuel drum.
            Assert.True(HeatMath.VesselFlux(3 * HeatMath.Flux(HeatMath.TimberBlock, 2), 3 * HeatMath.TimberBlock, false) > HeatMath.AtmosphericThreshold);
        }

        [Fact]
        public void ABurningBodyLightsWhatItTouchesInSecondsAndNothingFurtherOff()
        {
            var flux = HeatMath.BodyFlux(0.5);
            Assert.InRange(HeatMath.SecondsToLight(HeatMath.DryGrass, flux), 0.5, 2);
            Assert.InRange(HeatMath.SecondsToLight(HeatMath.Cloth, flux), 2, 8);     // within the 10 s a torched zombie burns
            Assert.True(HeatMath.SecondsToLight(HeatMath.Reinforced, flux) > 10);
            Assert.Equal(0, HeatMath.BodyFlux(1.6));
        }

        [Fact]
        public void ABrushInPassingLightsFineFuelAndClothButNotLivingGrass()
        {
            var flux = HeatMath.BodyFlux(0.5);
            Assert.True(HeatMath.BodyProgress(HeatMath.DryGrass, flux, 1) > 1);
            Assert.True(HeatMath.BodyProgress(HeatMath.Juniper, flux, 1) > 1);
            Assert.True(HeatMath.BodyProgress(HeatMath.Litter, flux, 1) > 1);
            Assert.True(HeatMath.BodyProgress(HeatMath.Cloth, flux, 1) >= 1);
            Assert.True(HeatMath.BodyProgress(HeatMath.GreenGrass, flux, 1) < 0.1);
            Assert.Equal(HeatMath.Progress(HeatMath.Timber, flux, 1), HeatMath.BodyProgress(HeatMath.Timber, flux, 1));
            Assert.Equal(0, HeatMath.BodyProgress(HeatMath.DryGrass, 0, 1));
        }

        [Fact]
        public void TheFeltHeatClimbsTowardFiveHundredAndTellsFiresApart()
        {
            Assert.Equal(0, HeatMath.FeltHeat(0));
            Assert.InRange(HeatMath.FeltHeat(2.5), 30, 40);
            Assert.InRange(HeatMath.FeltHeat(70), 420, 470);     // against a burning wall, on top of the weather
            Assert.True(HeatMath.FeltHeat(HeatMath.MostFlux) <= 500);
            Assert.True(HeatMath.FeltHeat(40) > HeatMath.FeltHeat(10) + 150);
        }

        [Fact]
        public void TanksFailSoonerTheHotterAndNotBelowTheirThreshold()
        {
            Assert.True(double.IsPositiveInfinity(HeatMath.SecondsToFail(39, 12, true)));
            Assert.InRange(HeatMath.SecondsToFail(40, 12, true), 350, 600);     // some minutes, as tank fire tests find
            Assert.True(HeatMath.SecondsToFail(100, 12, true) < HeatMath.SecondsToFail(40, 12, true));
            Assert.True(double.IsPositiveInfinity(HeatMath.SecondsToFail(14, 0.2, false)));
            Assert.InRange(HeatMath.SecondsToFail(60, 0.2, false), 120, 300);
        }
    }
}
