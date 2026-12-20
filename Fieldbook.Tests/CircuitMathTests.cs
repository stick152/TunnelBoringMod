using System;
using System.Linq;
using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class CircuitMathTests
    {
        // a 100 m strip starting at (1000, 2000) and running due north (+Z)
        private static CircuitMath.Frame North(bool fromStart = true, int side = 1)
        {
            return CircuitMath.FrameFor(1000f, 2000f, 0f, 100f, fromStart, side);
        }

        [Fact]
        public void TheFrameFromTheFarEndRunsTheOtherWay()
        {
            var f = North(false);
            Assert.Equal(1000f, f.OX, 2);
            Assert.Equal(2100f, f.OZ, 2);
            Assert.Equal(180f, f.Dir, 2);
        }

        [Fact]
        public void RightOfTheRunIsWestOfNorthAndEastOfSouth()
        {
            float x, z;
            North().At(0f, 10f, out x, out z);
            Assert.Equal(1010f, x, 2);              // heading north, right is +X
            North(false).At(0f, 10f, out x, out z);
            Assert.Equal(990f, x, 2);               // heading south, right is -X
        }

        [Fact]
        public void TheLandingCircuitHasFourCornersWithTheFinalPointingDownTheStrip()
        {
            var c = CircuitMath.Landing(North(), 30f);
            Assert.Equal(4, c.Count);
            Assert.Equal(CircuitMath.Leg.Downwind, c[0].Leg);
            Assert.Equal(CircuitMath.Leg.Base, c[1].Leg);
            Assert.Equal(CircuitMath.Leg.Final, c[2].Leg);
            Assert.Equal(0f, c[2].Heading, 2);                   // north
            Assert.Equal(1000f, c[3].X, 2);
            Assert.Equal(2008f, c[3].Z, 2);                      // the touchdown point, 8 m in
        }

        [Fact]
        public void DownwindRunsTheOppositeWayAndBaseCutsAcrossToTheCentreLine()
        {
            var c = CircuitMath.Landing(North(), 30f);
            Assert.Equal(180f, c[0].Heading, 2);
            Assert.Equal(1000f + CircuitMath.Offset, c[0].X, 2); // on the right-hand side
            Assert.Equal(2100f + CircuitMath.Extend, c[0].Z, 2);
            Assert.Equal(270f, c[1].Heading, 2);                 // base heads west, back to the centre line
            Assert.Equal(1000f, c[2].X, 2);
        }

        [Fact]
        public void TheFinalFixIsFinalLengthOutAtTheGlideHeight()
        {
            var c = CircuitMath.Landing(North(), 30f);
            Assert.Equal(2008f - CircuitMath.FinalLength, c[2].Z, 2);
            Assert.Equal(GyroMath.GlideHeight(CircuitMath.FinalLength), c[2].Alt, 3);
            Assert.Equal(0f, c[3].Alt, 3);
        }

        [Fact]
        public void NoLegIsLetDownSteeperThanTheLimit()
        {
            foreach (var h in new[] { 30f, 45f, CircuitMath.MaxHeight(100f) })
            {
                var c = CircuitMath.Landing(North(), h);
                for (var i = 0; i < c.Count - 1; i++)
                {
                    var run = (float)Math.Sqrt(Math.Pow(c[i + 1].X - c[i].X, 2) + Math.Pow(c[i + 1].Z - c[i].Z, 2));
                    var drop = c[i].Alt - c[i + 1].Alt;
                    if (c[i].Leg != CircuitMath.Leg.Final)
                    {
                        Assert.InRange(drop / run, -0.001f, CircuitMath.DescentGradient + 0.001f);
                    }
                }
            }
        }

        [Fact]
        public void TheHeightIsTheMinimumOrTheTallestPlusTheMarginAndNeverBeyondTheLetDown()
        {
            Assert.Equal(CircuitMath.MinHeight, CircuitMath.Height(5f, 100f), 3);
            Assert.Equal(40f + CircuitMath.TreeMargin, CircuitMath.Height(40f, 100f), 3);
            Assert.Equal(CircuitMath.MaxHeight(100f), CircuitMath.Height(500f, 100f), 3);
        }

        [Fact]
        public void TheLeftHandCircuitIsTheMirrorImage()
        {
            var r = CircuitMath.Landing(North(true, 1), 30f);
            var l = CircuitMath.Landing(North(true, -1), 30f);
            for (var i = 0; i < r.Count; i++)
            {
                Assert.Equal(2000f - r[i].X, l[i].X, 2);                          // mirrored about the centre line x = 1000
                Assert.Equal(r[i].Z, l[i].Z, 2);
                Assert.Equal(r[i].Alt, l[i].Alt, 3);
            }
        }

        [Fact]
        public void ADepartureClimbsStraightOutToHeightBeforeTheTurn()
        {
            var c = CircuitMath.Departure(North(), 30f);
            Assert.Equal(3, c.Count);
            Assert.Equal(CircuitMath.LiftoffRoll, c[0].Z - 2000f, 2);
            Assert.Equal(1000f, c[1].X, 2);                                   // still on the centre line
            Assert.Equal(30f, c[1].Alt, 3);
            var climb = c[1].Z - c[0].Z;
            Assert.Equal(30f / CircuitMath.ClimbGradient, climb, 2);          // 150 m of climb at 0.2
            Assert.Equal(c[1].Z, c[2].Z, 2);                                  // the turn comes only there
            Assert.Equal(1000f + CircuitMath.Offset, c[2].X, 2);
            Assert.Equal(30f, c[2].Alt, 3);
        }

        [Fact]
        public void ADepartureTurnsPastTheEndOfTheStrip()
        {
            var c = CircuitMath.Departure(North(), 30f);
            Assert.True(c[1].Z - 2000f > 100f);                               // the first turn is beyond the end of a 100 m strip
        }

        [Fact]
        public void AGoAroundClimbsAheadToHeightThenAcrossAndOntoTheDownwindLeg()
        {
            var c = CircuitMath.GoAround(North(), 30f, 20f, 10f);             // 20 m down the run, 10 m up
            Assert.Equal(CircuitMath.Leg.Departure, c[0].Leg);
            Assert.Equal(100f + CircuitMath.Extend, c[0].Z - 2000f, 2);               // 120 m would do for the climb, but the turn is made past the far end of the 100 m strip
            Assert.Equal(30f, c[0].Alt, 3);
            Assert.Equal(CircuitMath.Leg.Downwind, c[1].Leg);
            Assert.Equal(1000f + CircuitMath.Offset, c[1].X, 2);
            Assert.Equal(c[0].Z, c[1].Z, 2);
            Assert.Equal(CircuitMath.Leg.Final, c.Last().Leg);
            Assert.Equal(5, c.Count);                                          // climb end, across, base corner, final fix, touchdown
        }

        [Fact]
        public void AGoAroundTurnsLaterStillWhenTheClimbNeedsMoreRoomThanTheStrip()
        {
            var c = CircuitMath.GoAround(North(), 30f, 90f, 0f);              // 90 m down the run on the ground: 150 m more to climb 30 m
            Assert.Equal(90f + 30f / CircuitMath.ClimbGradient, c[0].Z - 2000f, 2);
        }

        [Fact]
        public void EveryTurnOnTheLandingCircuitIsAQuarterTurnOrLess()
        {
            var c = CircuitMath.Landing(North(), 30f);
            for (var i = 0; i + 1 < c.Count; i++)
            {
                Assert.InRange(Math.Abs(CircuitMath.DeltaAngle(c[i].Heading, c[i + 1].Heading)), 0f, 90.01f);
            }
        }

        [Fact]
        public void JoiningPicksTheNearestPointOnTheDownwindLegAtCircuitHeight()
        {
            var f = North();
            var j = CircuitMath.Join(f, 30f, 1300f, 2050f);                    // well to the right, abeam the middle of the strip
            Assert.Equal(1000f + CircuitMath.Offset, j.X, 2);
            Assert.Equal(2050f, j.Z, 2);
            Assert.Equal(30f, j.Alt, 3);
            Assert.Equal(180f, j.Heading, 2);
        }

        [Fact]
        public void JoiningIsKeptOffTheBaseCornerAndShortOfTheFarStart()
        {
            var f = North();
            var far = CircuitMath.Join(f, 30f, 1000f, 9000f);
            Assert.Equal(2000f + 100f + CircuitMath.Extend, far.Z, 2);
            var near = CircuitMath.Join(f, 30f, 1000f, -9000f);
            Assert.True(near.Z > 2008f - CircuitMath.FinalLength);
        }

        [Fact]
        public void OnFinalNeedsDistanceAndTheRightBearing()
        {
            var f = North();
            Assert.True(CircuitMath.OnFinal(f, 1000f, 1800f, 40f));            // dead ahead on the centre line
            Assert.False(CircuitMath.OnFinal(f, 1000f, 1980f, 40f));          // too close
            Assert.False(CircuitMath.OnFinal(f, 1300f, 1990f, 40f));          // off to the side
            Assert.False(CircuitMath.OnFinal(f, 1000f, 2200f, 40f));          // past it
        }
    }
}
