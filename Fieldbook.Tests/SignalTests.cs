using Fieldbook;
using Xunit;

namespace Fieldbook.Tests
{
    public class SignalTests
    {
        [Fact]
        public void FullAtZeroDistance() => Assert.Equal(1f, SignalMath.Strength(0, 0, 0), 3);

        [Fact]
        public void HalfAtHalfRangeOnSurface() => Assert.Equal(0.5f, SignalMath.Strength(200, 0, 0), 3);

        [Fact]
        public void NoLinkBeyondRange()
        {
            Assert.Equal(0f, SignalMath.Strength(401, 0, 0));
            Assert.Equal(0, SignalMath.BarCount(SignalMath.Strength(1000, 0, 0)));
        }

        [Fact]
        public void DepthShrinksRange()
        {
            Assert.True(SignalMath.EffectiveRange(1, 40) < SignalMath.EffectiveRange(1, 0));
            Assert.Equal(400f / (float)System.Math.E, SignalMath.EffectiveRange(1, 40), 2);
        }

        [Fact]
        public void DepthAtBothEndsAdds()
        {
            Assert.Equal(SignalMath.Strength(100, 0, 40), SignalMath.Strength(100, 40, 0), 5);
            Assert.Equal(SignalMath.Strength(100, 20, 20), SignalMath.Strength(100, 0, 40), 5);
        }

        [Fact]
        public void AboveGroundCountsAsOpenAir() => Assert.Equal(SignalMath.Strength(100, 0, 0), SignalMath.Strength(100, -30, -5), 5);

        [Fact]
        public void HigherTierReachesFurther() => Assert.True(SignalMath.Range(6) > SignalMath.Range(1));

        [Fact]
        public void BarsRunZeroToFour()
        {
            Assert.Equal(4, SignalMath.BarCount(1f));
            Assert.Equal(4, SignalMath.BarCount(0.76f));
            Assert.Equal(3, SignalMath.BarCount(0.75f));
            Assert.Equal(1, SignalMath.BarCount(0.01f));
            Assert.Equal(0, SignalMath.BarCount(0f));
        }

        [Fact]
        public void DeepDeviceNearbyStillLinks() => Assert.True(SignalMath.Strength(30, 0, 60) > 0f);

        [Fact]
        public void VeryDeepDeviceLosesLinkAtShortRange() => Assert.Equal(0f, SignalMath.Strength(150, 0, 120));
    }
}
