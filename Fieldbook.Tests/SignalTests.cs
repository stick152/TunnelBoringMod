using Fieldbook;
using Xunit;

namespace Fieldbook.Tests
{
    public class SignalTests
    {
        [Fact]
        public void FullAtZeroDistance() => Assert.Equal(1f, SignalMath.Strength(0, 0, 0, 1), 3);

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
            for (var t = 1; t <= 6; t++)
            {
                Assert.True(SignalMath.Range(t) > SignalMath.Range(t - 1));
                Assert.True(SignalMath.RockScale(t) > SignalMath.RockScale(t - 1));
            }
        }

        [Fact]
        public void DeviceWithoutRadioConceptUsesTheLaptopAlone() => Assert.Equal(SignalMath.Strength(500, 0, 0, 2), SignalMath.DeviceStrength(500, 0, 0, 2, -1), 5);

        [Fact]
        public void DeviceThatNeedsAModuleAndHasNoneHasNoLink() => Assert.Equal(0f, SignalMath.DeviceStrength(10, 0, 0, 6, 0));

        [Fact]
        public void TheWeakerRadioSetsTheLink()
        {
            Assert.Equal(SignalMath.Strength(5000, 0, 0, 2), SignalMath.DeviceStrength(5000, 0, 0, 6, 2), 5); // a tier 6 laptop talking to a tier 2 module
            Assert.Equal(SignalMath.Strength(5000, 0, 0, 2), SignalMath.DeviceStrength(5000, 0, 0, 2, 6), 5); // and the other way round
            Assert.Equal(0f, SignalMath.DeviceStrength(1500, 0, 0, 0, 6)); // the laptop's built-in radio (1 km) holds a tier 6 module to its own range
            Assert.True(SignalMath.DeviceStrength(500, 0, 0, 0, 6) > 0f);
        }

        [Fact]
        public void BuiltInRadioIsTheWeakestOne()
        {
            Assert.Equal(1000f, SignalMath.Range(0), 1);
            Assert.Equal(40f, SignalMath.RockScale(0), 1);
            Assert.Equal(SignalMath.Range(0), SignalMath.Range(-3));
        }

        [Fact]
        public void RockScaleRunsFrom50To152()
        {
            Assert.Equal(50f, SignalMath.RockScale(1), 1);
            Assert.Equal(152f, SignalMath.RockScale(6), 1);
        }

        [Fact]
        public void TierIsClamped()
        {
            Assert.Equal(SignalMath.Range(6), SignalMath.Range(9));
            Assert.Equal(SignalMath.RockScale(6), SignalMath.RockScale(9));
        }

        [Fact]
        public void RoadmapTableHolds()
        {
            // the figures written in the roadmap's radio module entry (metres, rounded)
            Assert.Equal(287f, SignalMath.EffectiveRange(0, 50), 0);
            Assert.Equal(82f, SignalMath.EffectiveRange(0, 100), 0);
            Assert.Equal(736f, SignalMath.EffectiveRange(1, 50), 0);
            Assert.Equal(271f, SignalMath.EffectiveRange(1, 100), 0);
            Assert.InRange(SignalMath.EffectiveRange(6, 50), 28780f, 28800f);
            Assert.InRange(SignalMath.EffectiveRange(6, 100), 20700f, 20740f);
        }

        [Fact]
        public void BetterTierAlwaysReachesFurtherAtAnyDepth()
        {
            foreach (var depth in new[] { 0f, 30f, 100f, 200f })
            {
                for (var t = 1; t <= 6; t++)
                {
                    Assert.True(SignalMath.EffectiveRange(t, depth) > SignalMath.EffectiveRange(t - 1, depth), "tier " + t + " at depth " + depth);
                }
            }
        }

        [Fact]
        public void DepthAtBothEndsAdds()
        {
            Assert.Equal(SignalMath.Strength(100, 0, 40, 1), SignalMath.Strength(100, 40, 0, 1), 5);
            Assert.Equal(SignalMath.Strength(100, 20, 20, 1), SignalMath.Strength(100, 0, 40, 1), 5);
        }

        [Fact]
        public void AboveGroundCountsAsOpenAir() => Assert.Equal(SignalMath.Strength(100, 0, 0, 1), SignalMath.Strength(100, -30, -5, 1), 5);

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
        public void BuiltInRadioLosesADeepDiggerAtAHundredMetres() => Assert.Equal(0f, SignalMath.Strength(100, 0, 100, 0));

        [Fact]
        public void TopModuleKeepsADeepDiggerFromFarAway() => Assert.True(SignalMath.Strength(5000, 0, 100, 6) > 0.5f);
    }
}
