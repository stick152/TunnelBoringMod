using System;
using TunnelBoringMod;
using Xunit;
using Point = TunnelBoringMod.LoaderLinkage.Point;

namespace Fieldbook.Tests
{
    public class HydraulicsTests
    {
        private static readonly Point Tip = new Point(7.8, 2.4);
        private static readonly bool[] All = { true, true, true };

        private static Hydraulics.Arm Arm(double boom = 0, double stick = 0, double tilt = 2.2)
        {
            Assert.True(Hydraulics.TryArm(ExcavatorLinkage.Digger, boom, stick, tilt, Tip, out var arm));
            return arm;
        }

        /// <summary>The way the teeth go when a joint turns: square to the line from its pin.</summary>
        private static Point Way(Hydraulics.Arm arm, int joint, int sign)
        {
            var z = arm.Tip.Z - arm.Pins[joint].Z;
            var y = arm.Tip.Y - arm.Pins[joint].Y;
            var r = Math.Sqrt(z * z + y * y);
            return new Point(-y / r * sign, z / r * sign);
        }

        [Fact]
        public void TheBucketAndStickForcesAreNearTheRealMachines()
        {
            var arm = Arm();
            var bucket = Hydraulics.Excavator.At(arm, Way(arm, Hydraulics.Bucket, -1), All).Each[Hydraulics.Bucket];
            var stick = Hydraulics.Excavator.At(arm, Way(arm, Hydraulics.Stick, -1), All).Each[Hydraulics.Stick];
            Assert.InRange(bucket, 125, 175);     // a Cat 320's is about 150
            Assert.InRange(stick, 75, 125);       // and 107
        }

        [Fact]
        public void TheBoomCanLiftTheMachineAtMostOfItsReach()
        {
            var down = new Point(0, -1);
            var arm = Arm(-25, -3, 2.2);
            var reach = Math.Abs(arm.Tip.Z - ExcavatorLinkage.SlewAt);
            Assert.True(Hydraulics.Excavator.At(arm, down, new[] { true, false, false }).Has > Hydraulics.Excavator.Stands(down, reach, 2.2, 0.6));
        }

        [Fact]
        public void ACylinderIsWeakerComingInThanGoingOut()
        {
            for (var j = 0; j < 3; j++) Assert.True(Hydraulics.Excavator.Force(j, false, Hydraulics.Excavator.Relief) < Hydraulics.Excavator.Force(j, true, Hydraulics.Excavator.Relief));
        }

        [Fact]
        public void TheFirstJointToGiveLimitsThePush()
        {
            var arm = Arm(-30, 30);
            var push = Hydraulics.Excavator.At(arm, new Point(-1, 0), new[] { false, true, false });
            Assert.Equal(push.Has, push.Each[push.Limit]);
            for (var j = 0; j < 3; j++) Assert.True(push.Has <= push.Each[j]);
        }

        [Fact]
        public void PushingDownFarOutLiftsTheMachineSooner()
        {
            var down = new Point(0, -1);
            Assert.True(Hydraulics.Excavator.Stands(down, 9, 2.2, 0.6) < Hydraulics.Excavator.Stands(down, 4, 2.2, 0.6));
            Assert.True(Hydraulics.Excavator.Stands(down, 6, 1.2, 0.6) < Hydraulics.Excavator.Stands(down, 6, 2.2, 0.6));
        }
    }
}
