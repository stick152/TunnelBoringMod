using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class GyroMathTests
    {
        [Fact]
        public void PitchForMatchesTheMeasuredSteadyClimbs()
        {
            // measured at 10 m/s: pitch 3 -> -0.7, pitch -7 -> -4.3 (steady, so no correction term)
            Assert.InRange(GyroMath.PitchFor(-0.7f, -0.7f), 0.5f, 2f);
            Assert.InRange(GyroMath.PitchFor(-4.3f, -4.3f), -9f, -6f);
            Assert.Equal(-3f, GyroMath.PitchFor(-2.4f, -2.4f), 1);
            // wanting less sink than it has asks for more nose than steady
            Assert.True(GyroMath.PitchFor(-2.5f, -4.3f) > GyroMath.PitchFor(-2.5f, -2.5f));
        }

        [Fact]
        public void FlareFloorFadesFromLevelFlightAtFourMetresToNothingAtTouchdown()
        {
            Assert.Equal(3f, GyroMath.FlareFloor(4f), 3);
            Assert.Equal(3f, GyroMath.FlareFloor(10f), 3);
            Assert.Equal(0f, GyroMath.FlareFloor(1.5f), 3);
            Assert.Equal(0f, GyroMath.FlareFloor(0.5f), 3);
            Assert.True(GyroMath.FlareFloor(3f) < GyroMath.FlareFloor(3.5f)); // 3 degrees is level: lower must be less than that, or it floats
        }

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
        public void ThePathsOwnSinkIsWhatAFollowerNeedsToHoldIt()
        {
            Assert.Equal(0.12f * 10.7f, GyroMath.GlideSink(50f, 10.7f), 3);   // the final glide
            Assert.Equal(0.3f * 10.7f, GyroMath.GlideSink(150f, 10.7f), 3);   // the steeper let-down before it
            Assert.Equal(0.21f * 10.7f, GyroMath.GlideSink(117.5f, 10.7f), 3); // halfway through the 35 m easing before the knee
            Assert.Equal(0.12f * 10.7f, GyroMath.GlideSink(100f, 10.7f), 3);   // the knee itself
            Assert.Equal(0f, GyroMath.GlideSink(-5f, 10.7f));                 // past the mark there is no path
            Assert.Equal(0f, GyroMath.GlideSink(50f, -3f));                   // going backwards: nothing
            // with only a 0.25 gain on the height error, holding that sink leaves this much height above the path (the 5 m seen in the log)
            Assert.InRange(GyroMath.GlideSink(50f, 10.7f) / 0.25f, 4.5f, 5.5f);
        }

        [Fact]
        public void ASteppedGroundLevelBecomesARamp()
        {
            // a 20 m tree appears in the look-ahead: the held level rises at no more than 4 m/s, not all at once
            var level = 10f;
            var first = GyroMath.EaseLevel(level, 30f, 0.02f);
            Assert.InRange(first - level, 0f, 4f * 0.02f + 1e-4f);
            for (var i = 0; i < 100; i++) { level = GyroMath.EaseLevel(level, 30f, 0.02f); }  // 2 s
            Assert.InRange(level, 10f, 10f + 4f * 2f + 1e-3f);
            for (var i = 0; i < 1000; i++) { level = GyroMath.EaseLevel(level, 30f, 0.02f); }
            Assert.Equal(30f, level, 1);                                                      // and it gets there
            // falling is slower still (1.5 m/s)
            Assert.InRange(level - GyroMath.EaseLevel(level, 0f, 1f), 0f, 1.5f + 1e-4f);
            Assert.Equal(12f, GyroMath.EaseLevel(12f, 12f, 0.02f));                           // level ground: no change
        }

        [Fact]
        public void TheFuelBudgetCoversTheTripTheLoiterAndTheLanding()
        {
            var perMetre = 1f / (0.15f * 1000f);                                 // the gyrocopter: 1/150 unit a metre
            Assert.Equal(120f * 9f + 300f, GyroMath.ReserveMetres, 3);            // two minutes of searching and the landing run
            Assert.Equal(1380f * perMetre, GyroMath.FuelNeeded(0f, perMetre), 4); // even a trip of nothing keeps the reserve
            // a 2000 m survey with 500 m out and 500 m back: 3000 m * 1.2 + the reserve, about 33 of the 80 units
            Assert.InRange(GyroMath.FuelNeeded(3000f, perMetre), 33f, 33.5f);
            Assert.Equal(0f, GyroMath.FuelNeeded(3000f, 0f));                     // fuel use switched off: nothing needed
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
            Assert.Equal(2f + 0.15f * 70f, GyroMath.TakeoffAllowance(100f), 3);
            Assert.True(GyroMath.TakeoffAllowance(250f) > GyroMath.TakeoffAllowance(100f));
        }
    }
}
