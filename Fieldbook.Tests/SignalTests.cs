using Fieldbook;
using Xunit;

namespace Fieldbook.Tests
{
    public class SignalTests
    {
        [Fact]
        public void FullAtZeroDistance() => Assert.Equal(1f, SignalMath.Strength(0, 0, 0), 3);

        [Fact]
        public void HalfAtHalfRangeOnSurface() => Assert.Equal(0.5f, SignalMath.Strength(SignalMath.Range(1) / 2f, 0, 0, 1), 3);

        [Fact]
        public void NoLinkBeyondRange()
        {
            Assert.Equal(0f, SignalMath.Strength(SignalMath.Range(1) + 1f, 0, 0, 1));
            Assert.Equal(0, SignalMath.BarCount(SignalMath.Strength(1000000, 0, 0, 6)));
        }

        [Fact]
        public void TierRangesRunFrom2To40Km()
        {
            Assert.Equal(2000f, SignalMath.Range(1), 1);
            Assert.Equal(40000f, SignalMath.Range(6), 1);
            for (var t = 2; t <= 6; t++)
            {
                Assert.True(SignalMath.Range(t) > SignalMath.Range(t - 1));
            }
        }

        [Fact]
        public void TierIsClamped()
        {
            Assert.Equal(SignalMath.Range(1), SignalMath.Range(0));
            Assert.Equal(SignalMath.Range(6), SignalMath.Range(9));
        }

        [Fact]
        public void DepthShrinksRange()
        {
            Assert.True(SignalMath.EffectiveRange(6, 40) < SignalMath.EffectiveRange(6, 0));
            Assert.Equal(SignalMath.Range(6) / (float)System.Math.E, SignalMath.EffectiveRange(6, 40), 1);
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
        public void BarsRunZeroToFour()
        {
            Assert.Equal(4, SignalMath.BarCount(1f));
            Assert.Equal(4, SignalMath.BarCount(0.76f));
            Assert.Equal(3, SignalMath.BarCount(0.75f));
            Assert.Equal(1, SignalMath.BarCount(0.01f));
            Assert.Equal(0, SignalMath.BarCount(0f));
        }

        [Fact]
        public void SurveyDistancesAreInRangeAtTopTier() => Assert.True(SignalMath.Strength(10000, 0, 0, 6) > 0.7f);

        [Fact]
        public void DeepDeviceNearbyStillLinks() => Assert.True(SignalMath.Strength(30, 0, 60) > 0f);

        [Fact]
        public void VeryDeepDeviceLosesLinkAtModerateRange() => Assert.Equal(0f, SignalMath.Strength(30000, 0, 120));
    }
}
