using System;
using System.Collections.Generic;
using TunnelBoringMod;
using Xunit;
using Part = TunnelBoringMod.ExcavatorLinkage.Part;
using Point = TunnelBoringMod.LoaderLinkage.Point;

namespace Fieldbook.Tests
{
    public class ExcavatorLinkageTests
    {
        private static readonly ExcavatorLinkage.Pins[] Both = { ExcavatorLinkage.Digger, ExcavatorLinkage.Claw };

        private static ExcavatorLinkage.Pose At(ExcavatorLinkage.Pins g, double boom, double stick, double length)
        {
            Assert.True(ExcavatorLinkage.TryPose(g, boom, stick, length, out var pose), $"{boom} {stick} {length}");
            return pose;
        }

        private static void Same(Point a, Point b) => Assert.True(LoaderLinkage.Distance(a, b) < 1e-6, $"{a} is not {b}");

        [Fact]
        public void TheModelledPoseMovesNothing()
        {
            foreach (var g in Both)
            {
                var pose = At(g, 0, 0, LoaderLinkage.Distance(g.TiltBase, g.Joint));
                foreach (var f in new[] { pose.Boom, pose.Stick, pose.Rocker, pose.Coupler, pose.Bucket, pose.BoomCylinder.Frame, pose.StickCylinder.Frame, pose.TiltCylinder.Frame })
                {
                    Assert.Equal(0, f.Turn, 6);
                    Same(f.Apply(new Point(3, 4)), new Point(3, 4));
                }
            }
        }

        [Fact]
        public void ThePinsStayTogetherThroughTheRange()
        {
            foreach (var g in Both)
            {
                for (var boom = ExcavatorLinkage.BoomLow; boom <= ExcavatorLinkage.BoomHigh; boom += 13)
                {
                    for (var stick = ExcavatorLinkage.StickIn; stick <= ExcavatorLinkage.StickOut; stick += 20)
                    {
                        for (var length = ExcavatorLinkage.TiltShort; length <= ExcavatorLinkage.TiltLong + 1e-9; length += 0.19)
                        {
                            var pose = At(g, boom, stick, length);
                            Same(pose.Boom.Apply(g.Stick), pose.Stick.Apply(g.Stick));
                            Same(pose.Stick.Apply(g.Rocker), pose.Rocker.Apply(g.Rocker));
                            Same(pose.Rocker.Apply(g.Joint), pose.Coupler.Apply(g.Joint));
                            Same(pose.Coupler.Apply(g.Coupler), pose.Bucket.Apply(g.Coupler));
                            Same(pose.Stick.Apply(g.Bucket), pose.Bucket.Apply(g.Bucket));
                            Assert.Equal(length, pose.TiltCylinder.Length, 6);
                        }
                    }
                }
            }
        }

        [Fact]
        public void RaisingReachingAndCurlingGoTheRightWay()
        {
            var g = ExcavatorLinkage.Digger;
            var rest = LoaderLinkage.Distance(g.TiltBase, g.Joint);
            Assert.True(At(g, 10, 0, rest).Boom.Apply(g.Stick).Y > g.Stick.Y);
            Assert.True(At(g, 0, 20, rest).Stick.Apply(g.Bucket).Z > g.Bucket.Z);
            // curling takes the teeth, below the pin, back toward the machine
            var teeth = new Point(8.1, 2.4);
            Assert.True(At(g, 0, 0, rest + 0.3).Bucket.Apply(teeth).Z < teeth.Z);
        }

        [Fact]
        public void ShuttingTheClawBringsTheTipsTogether()
        {
            var g = ExcavatorLinkage.Claw;
            ExcavatorLinkage.Jaw(g, true, ExcavatorLinkage.JawShut, out var outer, out _);
            ExcavatorLinkage.Jaw(g, false, ExcavatorLinkage.JawShut, out var inner, out var cylinder);
            var apart = outer.Apply(new Point(9.52, 1.78)).Z - inner.Apply(new Point(7.50, 1.78)).Z;
            Assert.InRange(apart, -0.2, 0.2);
            Assert.NotEqual(cylinder.Modelled, cylinder.Length, 3);
        }

        [Theory]
        // pieces from the models' mesh dumps: right, height, forward, low then high
        [InlineData(false, -0.37, 2.28, 1.27, 0.39, 6.80, 7.00, 172, Part.Boom)]
        [InlineData(false, 0.29, 1.60, 2.18, 0.55, 5.30, 3.91, 149, Part.BoomCylinder)]
        [InlineData(false, -0.28, 3.77, 6.60, 0.30, 7.61, 7.87, 190, Part.Stick)]
        [InlineData(false, -0.09, 6.00, 3.91, 0.11, 7.44, 6.77, 149, Part.StickCylinder)]
        [InlineData(false, -0.09, 4.61, 7.29, 0.11, 6.62, 8.14, 179, Part.TiltCylinder)]
        [InlineData(false, -0.64, 2.31, 7.65, 0.67, 3.82, 8.77, 158, Part.Bucket)]
        [InlineData(false, -0.16, 3.82, 8.17, 0.19, 4.48, 8.32, 136, Part.Coupler)]
        [InlineData(false, 0.22, 4.13, 7.56, 0.29, 4.67, 8.31, 74, Part.Rocker)]
        [InlineData(false, 0.02, 2.22, 0.27, 0.64, 7.25, 7.56, 162, Part.Hose)]
        [InlineData(false, -1.98, 1.41, 0.31, -0.67, 3.85, 2.73, 476, Part.House)]
        [InlineData(false, -0.60, 1.26, 0.22, 0.63, 2.57, 2.38, 224, Part.House)]
        [InlineData(false, 1.41, -0.52, 1.20, 2.45, -0.35, 1.61, 76, Part.RightShoe)]
        [InlineData(false, -2.04, -0.42, -3.39, -1.35, 0.77, 3.38, 257, Part.None)]
        [InlineData(true, -0.37, 2.28, 1.27, 0.39, 7.25, 6.60, 172, Part.Boom)]
        [InlineData(true, -0.28, 4.52, 5.99, 0.30, 7.84, 8.37, 190, Part.Stick)]
        [InlineData(true, -0.09, 6.21, 3.58, 0.11, 7.74, 6.10, 149, Part.StickCylinder)]
        [InlineData(true, -0.09, 5.43, 6.91, 0.11, 7.10, 8.36, 179, Part.TiltCylinder)]
        [InlineData(true, -0.35, 1.78, 8.41, 0.35, 4.23, 10.17, 472, Part.OuterJaw)]
        [InlineData(true, -0.22, 1.78, 6.85, 0.22, 4.23, 8.45, 436, Part.InnerJaw)]
        [InlineData(true, 0.08, 4.01, 8.54, 0.12, 4.34, 9.11, 30, Part.OuterCylinder)]
        [InlineData(true, -0.12, 4.01, 7.86, -0.08, 4.34, 8.42, 30, Part.InnerCylinder)]
        [InlineData(true, -0.29, 4.07, 8.59, 0.29, 4.22, 8.74, 60, Part.Head)]
        [InlineData(true, -0.55, 4.33, 7.94, 0.55, 4.49, 9.02, 215, Part.Bucket)]
        [InlineData(true, 0.22, 4.84, 7.94, 0.29, 5.52, 8.60, 74, Part.Rocker)]
        internal void PiecesGoWhereTheyBelong(bool claw, double r0, double y0, double f0, double r1, double y1, double f1, int triangles, Part part)
        {
            Assert.Equal(part, ExcavatorLinkage.Of(claw, r0, y0, f0, r1, y1, f1, triangles));
        }

        private static List<Point> Stadium()
        {
            var shoes = new List<Point>();
            for (var x = -2.5; x <= 2.5; x += 0.5)
            {
                shoes.Add(new Point(x, -0.4));
                shoes.Add(new Point(x, 1.1));
            }

            shoes.Add(new Point(-3.3, 0.35));
            shoes.Add(new Point(3.3, 0.35));
            return shoes;
        }

        [Fact]
        public void DrivingForwardRunsTheBottomBack()
        {
            var shoes = Stadium();
            var loop = new TrackLoop(shoes);
            var bottom = shoes.FindIndex(p => p.Z == 0 && p.Y < 0);
            var moved = loop.Move(bottom, 0.25).Apply(shoes[bottom]);
            Assert.Equal(-0.25, moved.Z, 6);
            Assert.Equal(-0.4, moved.Y, 6);
        }

        [Fact]
        public void AWholeTurnOfTheTrackComesBack()
        {
            var shoes = Stadium();
            var loop = new TrackLoop(shoes);
            for (var i = 0; i < shoes.Count; i++)
            {
                Same(loop.Move(i, 0).Apply(shoes[i]), shoes[i]);
                Same(loop.Move(i, loop.Round).Apply(shoes[i]), shoes[i]);
                Same(loop.Move(i, -loop.Round * 3).Apply(shoes[i]), shoes[i]);
            }
        }

        [Fact]
        public void TheGroundPushesBackMoreTheDeeperTheArmUpToAMost()
        {
            Assert.Equal(0, ExcavatorLinkage.BearUp(1000, 0, 0));
            Assert.Equal(3000, ExcavatorLinkage.BearUp(1000, 0.1, 0), 3);
            Assert.Equal(1000 * ExcavatorLinkage.BearMost, ExcavatorLinkage.BearUp(1000, 1, 0), 3);
            Assert.Equal(0, ExcavatorLinkage.BearUp(1000, 0.01, 5));   // already leaving: never pulls down
        }

        [Fact]
        public void ThePlantedArmGripsHarderTheHarderItIsPressed()
        {
            Assert.Equal(1000 * ExcavatorLinkage.GripLeast * ExcavatorLinkage.GripFriction, ExcavatorLinkage.GripMost(1000, 0), 3);
            Assert.True(ExcavatorLinkage.GripMost(1000, 9000) > ExcavatorLinkage.GripMost(1000, 4000));
        }
    }
}
