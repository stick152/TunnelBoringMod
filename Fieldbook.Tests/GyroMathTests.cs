using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class GyroMathTests
    {
        [Fact]
        public void GlidePathFallsToTheTouchdownPointAndNeverBelowIt()
        {
            Assert.Equal(0f, GyroMath.GlideHeight(0f));
            Assert.Equal(0f, GyroMath.GlideHeight(-50f));
            Assert.Equal(12f, GyroMath.GlideHeight(100f), 3);   // the last 100 m are the gentle final glide
            Assert.Equal(12f + 0.3f * 100f, GyroMath.GlideHeight(200f), 3); // before that it is the steeper let-down
            Assert.True(GyroMath.GlideHeight(200f) > GyroMath.GlideHeight(100f));
        }

        [Fact]
        public void ReachDistanceIsTheInverseOfTheGlidePath()
        {
            foreach (var h in new[] { 5f, 12f, 20f, 50f })
            {
                Assert.Equal(h, GyroMath.GlideHeight(GyroMath.ReachDistance(h)), 3);
            }

            Assert.Equal(0f, GyroMath.ReachDistance(-3f));
        }

        [Fact]
        public void SinkRateEasesOffNearTheGround()
        {
            Assert.Equal(GyroMath.MaxSink, GyroMath.SinkLimit(40f), 3); // high: the let-down rate
            Assert.True(GyroMath.SinkLimit(2f) < 1f);
            Assert.True(GyroMath.SinkLimit(0f) <= 0.4f + 1e-4f);        // a gentle touch-down
            Assert.True(GyroMath.SinkLimit(5f) > GyroMath.SinkLimit(1f));
            Assert.True(GyroMath.SinkLimit(-1f) > 0f);                   // never a zero or negative sink
        }

        [Fact]
        public void LettingDownTakesLongerFromHigherUp()
        {
            Assert.Equal(0f, GyroMath.GroundTime(0f), 3);
            Assert.True(GyroMath.GroundTime(8f) > GyroMath.GroundTime(4f));
            Assert.True(GyroMath.GroundTime(40f) > GyroMath.GroundTime(20f) + 5f); // the flat 3 m/s above the knee
            Assert.True(GyroMath.GroundTime(8f) > 5f && GyroMath.GroundTime(8f) < 12f);
        }

        [Fact]
        public void TooHighAtTheMarkMeansGoRound()
        {
            // the first survey landing: about 8 m up at the mark, 10.6 m/s, a 70 m strip: it needed ~95 m
            Assert.False(GyroMath.CanStillLand(8f, 10.6f, GyroMath.StripLength));
            Assert.True(GyroMath.CanStillLand(3.6f, 10.6f, GyroMath.StripLength + 30f)); // on the glide path 30 m before the mark
            Assert.True(GyroMath.CanStillLand(0f, 10f, 12f));
        }

        [Fact]
        public void EngineOutRangeKeepsAMarginAndGrowsWithHeight()
        {
            Assert.Equal(40f * 4f * 0.8f, GyroMath.EngineOutRange(40f, 4f), 3);
            Assert.True(GyroMath.EngineOutRange(80f, 4f) > GyroMath.EngineOutRange(40f, 4f));
            Assert.Equal(0f, GyroMath.EngineOutRange(-5f, 4f));
        }

        [Fact]
        public void SitePenaltyRanksWaterAndBuildingsWorseThanSlopeAndDistance()
        {
            var flat = GyroMath.SitePenalty(0, 0, 0, 0.5f, 100f);
            Assert.True(GyroMath.SitePenalty(0, 0, 0, 3f, 100f) > flat);
            Assert.True(GyroMath.SitePenalty(0, 0, 1, 0.5f, 100f) > GyroMath.SitePenalty(0, 0, 0, 3f, 100f));
            Assert.True(GyroMath.SitePenalty(0, 1, 0, 0.5f, 100f) > GyroMath.SitePenalty(0, 0, 1, 0.5f, 100f));
            Assert.True(GyroMath.SitePenalty(0, 0, 0, 0.5f, 200f) > flat); // nearer wins a tie
        }

        [Fact]
        public void TakeoffAllowanceGrowsWithDistanceFromTheRun()
        {
            Assert.Equal(2f, GyroMath.TakeoffAllowance(10f));
            Assert.Equal(2f, GyroMath.TakeoffAllowance(30f));
            Assert.Equal(2f + 0.08f * 70f, GyroMath.TakeoffAllowance(100f), 3);
            Assert.True(GyroMath.TakeoffAllowance(250f) > GyroMath.TakeoffAllowance(100f));
        }
    }
}
