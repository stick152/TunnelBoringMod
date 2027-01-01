using System;
using TunnelBoringMod;
using Xunit;
using Xunit.Abstractions;

namespace Fieldbook.Tests
{
    /// <summary>The backhoe against the Deere 310L's published figures, and what its planted bucket must be able to do.</summary>
    public class BackhoeTests
    {
        private readonly ITestOutputHelper output;
        public BackhoeTests(ITestOutputHelper output) { this.output = output; }

        private static Hydraulics Machine => Hydraulics.Backhoe;

        private static BackhoeSim Sim(double reach, SoilForce.Soil soil = null, bool stabilised = false, double? front = null)
        {
            var (boom, stick) = BackhoeSim.Stance(reach, 1.14);
            return new BackhoeSim(boom, stick, 1.14, soil ?? SoilForce.Rock, stabilised, front);
        }

        private void Say(BackhoeSim s, string what) =>
            output.WriteLine($"{what}: z {s.Z:F2}, height {s.Y:F2}, nose {s.NoseDegrees:F1}, boom {s.Boom:F0}, stick {s.Stick:F0}, reach {s.Reach():F1}, lowest {s.Lowest:F2}, over {s.MostOver:F1}");

        private static void Sound(BackhoeSim s)
        {
            Assert.True(s.Lowest > -0.4, $"the bucket sank to {s.Lowest:F2}");
            Assert.True(s.MostOver < 3, $"a joint was asked {s.MostOver:F0} kN.m more than its cylinders have");
        }

        /// <summary>The most at the teeth as it is rated: at the best angle, the bucket set to reach furthest from the stick's pin.</summary>
        [Fact]
        public void TheCylindersGiveThe310LsDiggingForces()
        {
            double crowd = 0, curl = 0;
            for (var stick = RearLinkage.StickOut; stick <= RearLinkage.StickIn; stick += 1)
            {
                double far = 0, lever = 0;
                for (var length = RearLinkage.BucketShort; length <= RearLinkage.BucketLong; length += 0.005)
                {
                    if (!RearArm.TryArm(20, stick, length, RearArm.Teeth, out var arm)) continue;
                    double From(int j) => Math.Sqrt(Math.Pow(arm.Tip.Z - arm.Pins[j].Z, 2) + Math.Pow(arm.Tip.Y - arm.Pins[j].Y, 2));
                    curl = Math.Max(curl, Math.Abs(arm.Lever[2]) * Machine.Force(2, true, Machine.Relief) / From(2));
                    if (From(1) > far) (far, lever) = (From(1), Math.Abs(arm.Lever[1]));
                }

                crowd = Math.Max(crowd, lever * Machine.Force(1, true, Machine.Relief) / far);
            }

            output.WriteLine($"crowd {crowd:F1} kN, bucket {curl:F1} kN");
            Assert.InRange(crowd, 30.5, 31.7);
            Assert.InRange(curl, 47.3, 49.1);
        }

        [Fact]
        public void TheCylindersTakeTheTimesTheirOilDoes()
        {
            Assert.Equal(4.4, Machine.Seconds(Hydraulics.Boom, true), 1);       // boom up (a Deere 310 tests at 4.5)
            Assert.Equal(3.3, Machine.Seconds(Hydraulics.Boom, false), 1);      // and down (4.1)
            Assert.Equal(3.0, Machine.Seconds(Hydraulics.Stick, true), 1);      // stick in (3.6)
            Assert.Equal(2.5, Machine.Seconds(Hydraulics.Bucket, true), 1);     // curl (2.3)
            var alone = Machine.Speeds(1, 0, 0).boom;
            Assert.Equal(alone / 2, Machine.Speeds(1, 1, 0).boom, 6);           // one pump between them
        }

        [Fact]
        public void TheBoomLiftsTheBackOffItsTyres()
        {
            var s = Sim(4);
            s.Run(2, 1, 0, 0);
            Say(s, "boom down");
            Assert.True(s.NoseDegrees > 4, $"the back rose {s.NoseDegrees:F1} degrees");
            Sound(s);
        }

        [Theory]
        [InlineData(4)]
        [InlineData(4.5)]
        public void OnItsTyresTheStickDrawsItToTheBucket(double reach)
        {
            var s = Sim(reach);
            s.Run(0.3, 1, 0, 0);
            var from = s.Z;
            s.Feathered(3, -1);
            Say(s, "stick in on tyres");
            Assert.True(s.Z - from > 0.5, $"dragged {s.Z - from:F2} m");
            Sound(s);
        }

        [Fact]
        public void OnItsTyresTheStickCanPushItAway()
        {
            var s = Sim(3.5);
            s.Run(0.3, 1, 0, 0);
            var from = s.Z;
            s.Feathered(3, 1);
            Say(s, "stick out on tyres");
            Assert.True(from - s.Z > 0.3, $"pushed {from - s.Z:F2} m");
            Sound(s);
        }

        [Fact]
        public void OnItsStabilisersItStaysPut()
        {
            var s = Sim(4, stabilised: true);
            s.Run(0.3, 1, 0, 0);
            var from = s.Z;
            s.Feathered(3, -1);
            Say(s, "stick in, stabilised");
            Assert.InRange(s.Z - from, -0.1, 0.1);
            Sound(s);
        }

        /// <summary>Stabilisers up, resting on the flat of the front bucket (play-test 2027-01-01: it would not drag).</summary>
        [Theory]
        [InlineData(4)]
        [InlineData(4.5)]
        public void TheStickDragsItOnTheFlatOfItsFrontBucket(double reach)
        {
            var s = Sim(reach, front: SoilForce.Sliding(SoilForce.Rock));
            s.Run(0.3, 1, 0, 0);
            var from = s.Z;
            s.Feathered(3, -1);
            Say(s, "stick in, on the front bucket's flat");
            Assert.True(s.Z - from > 0.5, $"dragged {s.Z - from:F2} m");
            Sound(s);
        }

        [Fact]
        public void LeftRestingItStaysWhereItIs()
        {
            var s = Sim(4);
            s.Run(0.15, 1, 0, 0);
            s.Run(1, 0, 0, 0);
            var (z, y, nose) = (s.Z, s.Y, s.NoseDegrees);
            s.Run(5, 0, 0, 0);
            Say(s, "resting");
            Assert.InRange(s.Z - z, -0.05, 0.05);
            Assert.InRange(s.Y - y, -0.08, 0.08);
            Assert.InRange(s.NoseDegrees - nose, -1.5, 1.5);
            Sound(s);
        }

        [Fact]
        public void TheBoomCanAlwaysBeRaisedOffWhatItIsDoing()
        {
            var s = Sim(4);
            s.Run(0.5, 1, 0, 0);
            s.Run(2, 1, 0, 0);
            var from = s.Boom;
            s.Run(1, -1, 0, 0);
            Assert.Equal(Math.Max(RearLinkage.BoomHigh, from + Machine.Speeds(-1, 0, 0).boom), s.Boom, 0);
        }

        [Fact]
        public void TheRealMachinesSoilsAreWithinTheBucket()
        {
            // what 48 kN can take a bite of with a 0.7 m bucket: soil yes, rock no
            Assert.True(SoilForce.Cuts(SoilForce.Topsoil, Machine.BucketForce, Machine.BucketWide));
            Assert.True(SoilForce.Cuts(SoilForce.Sand, Machine.BucketForce, Machine.BucketWide));
            Assert.False(SoilForce.Cuts(SoilForce.Rock, Machine.BucketForce, Machine.BucketWide));
        }

        [Fact]
        public void FrontBucketCutsBelowTheWheelsOnlyWithItsLipTippedDown()
        {
            Assert.Equal(10.0, LoaderLinkage.CutFloor(10, 0), 3);
            Assert.Equal(10.0, LoaderLinkage.CutFloor(10, 20), 3);
            Assert.Equal(9.8, LoaderLinkage.CutFloor(10, -10), 3);
        }

        [Fact]
        public void FrontBucketDigsSoilDrivingAndBreaksOutCurlingButNotRock()
        {
            var driving = LoaderLinkage.Has(false, false, true, SoilForce.Topsoil.Tyre, 64.2);
            var curling = LoaderLinkage.Has(true, false, false, SoilForce.Topsoil.Tyre, 64.2);
            Assert.Equal(41.6, curling, 1);
            Assert.InRange(driving, 30, 40);
            Assert.True(SoilForce.Cut(SoilForce.Topsoil, 0.2, 2.2) < driving);
            Assert.True(SoilForce.Cut(SoilForce.Topsoil, 1.0, 2.2) > curling);
            Assert.False(SoilForce.Cuts(SoilForce.Rock, LoaderLinkage.Breakout, 2.2));
            Assert.False(SoilForce.Cuts(SoilForce.WeakRock, LoaderLinkage.Breakout, 2.2));
        }
}
}
