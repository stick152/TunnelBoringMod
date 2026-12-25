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
    }
}
