using System;
using TunnelBoringMod;
using Xunit;
using Part = TunnelBoringMod.RearLinkage.Part;

namespace Fieldbook.Tests
{
    public class RearLinkageTests
    {
        private static RearLinkage.Pose At(double boom, double stick, double length)
        {
            Assert.True(RearLinkage.TryPose(boom, stick, length, out var pose), $"{boom} {stick} {length}");
            return pose;
        }

        [Fact]
        public void TheModelledPoseMovesNothing()
        {
            var pose = At(0, 0, RearLinkage.BucketRest);
            foreach (var p in new[] { pose.Boom, pose.StickCylinder, pose.Stick, pose.BucketCylinder, pose.Rocker, pose.Coupler, pose.Bucket })
            {
                Assert.Equal(0, p.Turn, 6);
                Assert.Equal(p.Pin.Z, p.At.Z, 6);
                Assert.Equal(p.Pin.Y, p.At.Y, 6);
            }
        }

        [Fact]
        public void EveryReachableSettingHolds()
        {
            for (var boom = RearLinkage.BoomHigh; boom <= RearLinkage.BoomLow; boom += 5)
            for (var stick = RearLinkage.StickOut; stick <= RearLinkage.StickIn; stick += 5)
            for (var length = RearLinkage.BucketShort; length <= RearLinkage.BucketLong + 1e-9; length += 0.01)
            {
                var pose = At(boom, stick, length);
                // the stick's rod never goes back inside its barrel, which ends 0.96 m up
                Assert.True(pose.StickLength > 1.04, $"stick cylinder {pose.StickLength}");
            }
        }

        [Fact]
        public void LoweringTheBoomTakesItsTopBackAndDown()
        {
            var top = At(40, 0, RearLinkage.BucketRest).Stick.At;
            Assert.True(top.Z < RearLinkage.StickPivot.Z - 0.5);
            Assert.True(top.Y < RearLinkage.StickPivot.Y);
        }

        [Fact]
        public void ALongerBucketCylinderCurlsTowardTheMachine()
        {
            var curled = At(0, 0, RearLinkage.BucketRest + 0.1).Bucket.Turn;
            var dumped = At(0, 0, RearLinkage.BucketShort).Bucket.Turn;
            Assert.True(curled > 10, $"curled {curled}");
            Assert.True(dumped < -10, $"dumped {dumped}");
        }

        [Fact]
        public void ABarrelShortensOnlyWhenTheRodHasNowhereToGo()
        {
            var modelled = RearLinkage.BucketRest;
            double Barrel(double length) => RearLinkage.Slide(RearLinkage.BucketBarrel, modelled, length, RearLinkage.BucketBarrel);
            Assert.Equal(RearLinkage.BucketBarrel, Barrel(modelled), 6);
            Assert.Equal(RearLinkage.BucketBarrel, Barrel(RearLinkage.BucketLong), 6);
            Assert.True(Barrel(RearLinkage.BucketShort) <= RearLinkage.BucketShort - 0.08 + 1e-9);
        }

        [Fact]
        public void AStabiliserSwingsItsPadDownToTheGround()
        {
            var angle = RearLinkage.LegDown * Math.PI / 180;
            Assert.InRange(RearLinkage.LegDown, 120, 150);
            // the pad's pin ends its sole's depth above the ground, and the pad lies flat
            Assert.Equal(RearLinkage.PadSole, RearLinkage.LegPivotUp + RearLinkage.LegLength * Math.Cos(angle), 6);
            Assert.Equal(90, RearLinkage.PadTurn(RearLinkage.LegDown), 6);
            RearLinkage.LegPoint(1, RearLinkage.LegPivotUp, out var x, out _, out var z);
            Assert.Equal(0.80, x, 2);
            Assert.Equal(-1.62, z, 2);
        }

        [Theory]
        // the bounds of pieces of the model, as dumped by tbm digger pieces
        [InlineData(-0.35f, 0.69f, -3.45f, 0.35f, 1.47f, -2.88f, Part.Bucket)]
        [InlineData(-0.28f, 0.64f, -2.96f, -0.22f, 0.74f, -2.77f, Part.Bucket)]
        [InlineData(0.12f, 1.36f, -3.34f, 0.14f, 1.60f, -2.95f, Part.Bucket)]
        [InlineData(0.12f, 1.66f, -3.34f, 0.15f, 1.87f, -2.93f, Part.Rocker)]
        [InlineData(-0.09f, 1.39f, -3.34f, 0.09f, 1.74f, -3.24f, Part.Coupler)]
        [InlineData(-0.05f, 1.77f, -3.31f, 0.02f, 1.85f, -3.23f, Part.Coupler)]
        [InlineData(-0.07f, 1.83f, -3.28f, 0.04f, 2.99f, -2.73f, Part.BucketCylinder)]
        [InlineData(-0.04f, 2.03f, -3.14f, 0.02f, 2.87f, -2.71f, Part.BucketCylinder)]
        [InlineData(-0.15f, 1.47f, -3.11f, 0.15f, 3.49f, -2.36f, Part.Stick)]
        [InlineData(-0.11f, 3.09f, -2.80f, 0.11f, 3.40f, -2.61f, Part.Stick)]
        [InlineData(-0.04f, 3.34f, -2.47f, 0.03f, 3.42f, -2.39f, Part.Stick)]
        [InlineData(-0.04f, 2.82f, -2.77f, -0.02f, 2.87f, -2.71f, Part.Stick)]
        [InlineData(-0.06f, 1.70f, -2.45f, 0.06f, 3.36f, -1.91f, Part.StickCylinder)]
        [InlineData(-0.02f, 1.78f, -2.19f, 0.03f, 2.66f, -1.88f, Part.StickCylinder)]
        [InlineData(-0.15f, 0.92f, -2.59f, 0.15f, 3.08f, -1.89f, Part.Boom)]
        [InlineData(0.14f, 2.80f, -2.58f, 0.16f, 3.19f, -2.41f, Part.Boom)]
        [InlineData(-0.03f, 1.81f, -1.93f, 0.00f, 1.84f, -1.92f, Part.Boom)]
        [InlineData(-0.10f, 0.96f, -2.34f, 0.10f, 1.59f, -1.88f, Part.Post)]
        [InlineData(-0.04f, 0.95f, -2.01f, 0.04f, 1.60f, -1.91f, Part.Post)]
        [InlineData(0.07f, 1.13f, -2.08f, 0.17f, 1.21f, -1.99f, Part.Post)]
        [InlineData(0.68f, 0.69f, -1.75f, 0.91f, 1.94f, -1.49f, Part.RightLeg)]
        [InlineData(-0.91f, 0.69f, -1.75f, -0.68f, 1.94f, -1.49f, Part.LeftLeg)]
        [InlineData(0.70f, 1.46f, -1.84f, 1.04f, 1.95f, -1.49f, Part.RightPad)]
        [InlineData(-1.04f, 1.46f, -1.84f, -0.70f, 1.95f, -1.49f, Part.LeftPad)]
        // the channels the legs stand in stay
        [InlineData(0.59f, 0.69f, -1.74f, 0.91f, 1.53f, -1.40f, Part.None)]
        [InlineData(-0.91f, 0.69f, -1.74f, -0.59f, 1.53f, -1.40f, Part.None)]
        // the frame stays: the swing bracket, the swing cylinders, the cross beams, the box, the upper boxes
        [InlineData(-0.19f, 1.05f, -2.04f, 0.19f, 1.10f, -1.76f, Part.None)]
        [InlineData(-0.16f, 1.23f, -1.92f, 0.16f, 1.29f, -1.75f, Part.None)]
        [InlineData(0.10f, 1.14f, -2.00f, 0.14f, 1.19f, -1.77f, Part.None)]
        [InlineData(-0.61f, 0.75f, -1.74f, 0.61f, 0.83f, -1.55f, Part.None)]
        [InlineData(-0.44f, 0.73f, -1.58f, 0.44f, 1.65f, -1.23f, Part.None)]
        public void PiecesGoToTheirParts(float xlo, float ylo, float zlo, float xhi, float yhi, float zhi, object part)
        {
            Assert.Equal((Part)part, RearLinkage.Of(xlo, ylo, zlo, xhi, yhi, zhi));
        }
    }
}
