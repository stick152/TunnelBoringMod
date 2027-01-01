using System;
using TunnelBoringMod;
using Xunit;
using Xunit.Abstractions;

namespace Fieldbook.Tests
{
    /// <summary>What the planted excavator must be able to do, and must not.</summary>
    public class PlantMathTests
    {
        private readonly ITestOutputHelper output;
        public PlantMathTests(ITestOutputHelper output) { this.output = output; }

        private PlantSim Sim(double reach, bool heel = false, SoilForce.Soil soil = null, double facing = 1, bool? hooked = null)
        {
            var contact = heel ? PlantSim.Heel : PlantSim.Teeth;
            var (boom, stick, tilt) = PlantSim.Stance(contact, reach, heel ? ExcavatorLinkage.TiltLong - 0.05 : 2.4);
            var ground = soil ?? SoilForce.Rock;
            return new PlantSim(boom, stick, tilt, contact, ground, hooked ?? (!heel && ground.Cohesion >= 1000), facing);
        }

        private void Say(PlantSim s, string what) =>
            output.WriteLine($"{what}: z {s.Z:F2}, height {s.Y:F2}, nose {s.NoseDegrees:F1}, boom {s.Boom:F0}, stick {s.Stick:F0}, reach {s.Reach():F1}, lowest {s.Lowest:F2}, over {s.MostOver:F1}, stalled {s.Stalled}");

        private static void Sound(PlantSim s)
        {
            Assert.True(s.Lowest > -0.4, $"the bucket sank to {s.Lowest:F2}");
            Assert.True(s.MostOver < 5, $"a joint was asked {s.MostOver:F0} kN.m more than its cylinders have");
        }

        [Theory]
        [InlineData(6, false, 1)]
        [InlineData(8, false, 1)]
        [InlineData(6, true, 1)]
        [InlineData(8, true, 1)]
        [InlineData(7, false, -1)]
        public void TheBoomLiftsTheEndItPushesDownBeyond(int reach, bool heel, int facing)
        {
            var s = Sim(reach, heel, facing: facing);
            s.Run(2.5, 1, 0, 0);
            Say(s, "boom down");
            Assert.True(s.NoseDegrees * facing > 4, $"nose {s.NoseDegrees:F1}");
            Sound(s);
        }

        [Theory]
        [InlineData(7)]
        [InlineData(8)]
        public void TheStickDragsTheMachineAlongPaving(int reach)
        {
            var s = Sim(reach);
            s.Run(0.3, 1, 0, 0);
            var from = s.Z;
            s.Feathered(4, -1);
            Say(s, "stick in, boom fed down");
            Assert.True(s.Z - from > 0.5, $"dragged {s.Z - from:F2} m");
            Sound(s);
        }

        [Theory]
        [InlineData(8)]
        [InlineData(9)]
        public void BoomDownAndStickInDragItWithTheArmOut(int reach)
        {
            var s = Sim(reach);
            s.Run(0.3, 1, 0, 0);
            var from = s.Z;
            s.Run(5, 1, -1, 0);
            Say(s, "boom down and stick in");
            Assert.True(s.Z - from > 1.5, $"dragged {s.Z - from:F2} m");
            Sound(s);
        }

        [Fact]
        public void TheCylindersTakeTheRealMachinesTimes()
        {
            Assert.Equal(3.99, Hydraulics.Excavator.Seconds(Hydraulics.Boom, true), 2);      // boom up
            Assert.Equal(3.24, Hydraulics.Excavator.Seconds(Hydraulics.Stick, true), 2);     // stick in
            Assert.Equal(3.49, Hydraulics.Excavator.Seconds(Hydraulics.Bucket, true), 2);    // curl
            var alone = Hydraulics.Excavator.Speeds(1, 0, 0).boom;
            Assert.Equal(alone / 2, Hydraulics.Excavator.Speeds(1, 1, 0).boom, 6);           // two levers share the pumps
        }

        [Fact]
        public void OnPavingTheStickRunningOutCannotPushItBack()
        {
            // the stick's cylinder pushes the teeth away with its rod side, about half the force it draws them in with
            var s = Sim(7);
            s.Run(0.3, 1, 0, 0);
            var from = s.Z;
            s.Feathered(4, 1);
            Say(s, "stick out, boom fed down");
            Assert.InRange(from - s.Z, -0.1, 0.1);
            Sound(s);
        }

        [Theory]
        [InlineData(9)]
        [InlineData(10)]
        public void FarOutTheArmFoldsRatherThanSinking(int reach)
        {
            var s = Sim(reach);
            s.Run(4, 1, 0, 0);
            s.Run(3, 0, 1, 0);
            Say(s, "held far out");
            Sound(s);
        }

        [Theory]
        [InlineData(1, 0, 0)]    // pushed down
        [InlineData(0, -1, 0)]   // stick drawn in
        [InlineData(0, 1, 0)]    // stick run out, which the ground or a cylinder may refuse
        public void TheBoomCanAlwaysBeRaisedOffWhatItIsDoing(int boomDown, int stickOut, int curl)
        {
            var s = Sim(7);
            s.Run(0.5, 1, 0, 0);
            s.Run(2, boomDown, stickOut, curl);
            var from = s.Boom;
            s.Run(1, -1, 0, 0);
            Assert.Equal(Math.Min(ExcavatorLinkage.BoomHigh, from + Hydraulics.Excavator.Speeds(1, 0, 0).boom), s.Boom, 0);
        }

        [Fact]
        public void AMachineLeftRestingStaysWhereItIs()
        {
            var s = Sim(7);
            s.Run(0.15, 1, 0, 0);
            s.Run(1, 0, 0, 0);   // settle
            var (z, y, nose) = (s.Z, s.Y, s.NoseDegrees);
            s.Run(5, 0, 0, 0);
            Say(s, "resting");
            Assert.InRange(s.Z - z, -0.05, 0.05);
            Assert.InRange(s.Y - y, -0.08, 0.08);
            Assert.InRange(s.NoseDegrees - nose, -1.5, 1.5);
            Sound(s);
        }

        [Fact]
        public void WithNothingPlantedItStandsLevelOnItsTracks()
        {
            var (boom, stick, tilt) = PlantSim.Stance(PlantSim.Teeth, 7, 2.4);
            var s = new PlantSim(boom + 15, stick, tilt, PlantSim.Teeth, SoilForce.Rock, true);
            s.Run(3, 0, 0, 0);
            Assert.False(s.Planted);
            Assert.InRange(s.Y, 1.05, 1.15);
            Assert.InRange(s.NoseDegrees, -0.5, 0.5);
            Assert.InRange(s.Z, -0.01, 0.01);
        }

        [Fact]
        public void EachJointsLimitsAgreeWithThePushInOneDirection()
        {
            Assert.True(Hydraulics.TryArm(ExcavatorLinkage.Digger, -20, 5, 2.4, PlantSim.Teeth, out var arm));
            var all = new[] { true, true, true };
            var joints = Hydraulics.Excavator.Joints(arm, all);
            for (var a = 0; a < 8; a++)
            {
                var way = new LoaderLinkage.Point(Math.Cos(a * Math.PI / 4), Math.Sin(a * Math.PI / 4));
                var each = Hydraulics.Excavator.At(arm, way, all).Each;
                for (var j = 0; j < 3; j++)
                {
                    // the teeth push the ground that way, so the ground pushes the machine the other
                    var per = -(joints[j].Forward * way.Z + joints[j].Up * way.Y);
                    if (Math.Abs(per) < 0.05) continue;
                    Assert.Equal(each[j], (per > 0 ? joints[j].Most : -joints[j].Least) / Math.Abs(per), 3);
                }
            }
        }
    }
}
