using System;
using Xunit;
using Tbm = TunnelBoringMod;

namespace Fieldbook.Tests
{
    public class MotoTests
    {
        [Fact]
        public void EveryCylinderHasAnIntakeAndAnExhaust()
        {
            var sum = new int[8];
            for (var k = 0; k < Tbm.MotoShape.Rods; k++) sum[Tbm.MotoShape.Cylinder[k]] += 1 + Tbm.MotoShape.Valve[k] * 10;
            foreach (var one in sum) Assert.Equal(12, one);
            Assert.Equal(Tbm.MotoShape.None, Tbm.MotoShape.Match(5f, 5f, 5f, 6f, 6f, 6f));
        }

        [Fact]
        public void EveryValveOpensOnceACycleAndNoFurtherThanItsLift()
        {
            for (var k = 0; k < Tbm.MotoShape.Rods; k++)
            {
                int cylinder = Tbm.MotoShape.Cylinder[k], valve = Tbm.MotoShape.Valve[k], opened = 0;
                var was = Tbm.MotoMath.Valve(0.999f, cylinder, valve) > 0f;
                for (var i = 0; i < 1000; i++)
                {
                    var lift = Tbm.MotoMath.Valve(i / 1000f, cylinder, valve);
                    Assert.InRange(lift, 0f, Tbm.MotoMath.Lift);
                    if (lift > 0f && !was) opened++;
                    was = lift > 0f;
                }

                Assert.Equal(1, opened);
            }
        }

        [Fact]
        public void ChainLinksMoveTheDistanceAskedOnTheRunsAndRoundTheSprocket()
        {
            foreach (var chain in new[] { Tbm.MotoMath.Rear, Tbm.MotoMath.Primary })
            {
                var by = chain.Pitch * 0.9f;
                var points = new[] { (chain.Top.Y, chain.Top.Z), (chain.Bottom.Y, chain.Bottom.Z), (chain.Y, chain.Z - chain.Radius) };
                foreach (var (y, z) in points)
                {
                    chain.Move(y, z, by, out var toY, out var toZ);
                    Assert.Equal(by, (float)Math.Sqrt((toY - y) * (toY - y) + (toZ - z) * (toZ - z)), 3);
                }

                chain.Move(chain.Top.Y, chain.Top.Z, by, out _, out var topZ);
                chain.Move(chain.Bottom.Y, chain.Bottom.Z, by, out _, out var bottomZ);
                Assert.True(topZ > chain.Top.Z && bottomZ < chain.Bottom.Z);
                // round the back it rises, turning the way that drives forward
                chain.Move(chain.Y, chain.Z - chain.Radius, by, out var backY, out _);
                Assert.True(backY > chain.Y);
            }
        }

        [Fact]
        public void TheRearArmCarriesTheAxleAsFarAsAskedAndTheChainFollows()
        {
            foreach (var travel in new[] { Tbm.MotoMath.RearDroop, Tbm.MotoMath.RearBump })
            {
                var angle = Tbm.MotoMath.ArmAngle(travel);
                Tbm.MotoMath.Arm(Tbm.MotoMath.AxleY, Tbm.MotoMath.AxleZ, angle, out var y, out var z);
                Assert.Equal(travel, y - Tbm.MotoMath.AxleY, 2);
                // the chain's far end goes with the axle, its near end stays on the gearbox
                Tbm.MotoMath.ChainSwing(Tbm.MotoMath.AxleY, Tbm.MotoMath.AxleZ, angle, out var chainY, out var chainZ);
                Assert.Equal(y, chainY, 4);
                Assert.Equal(z, chainZ, 4);
                Tbm.MotoMath.ChainSwing(Tbm.MotoMath.GearY, Tbm.MotoMath.GearZ, angle, out var gearY, out var gearZ);
                Assert.Equal(Tbm.MotoMath.GearY, gearY, 4);
                Assert.Equal(Tbm.MotoMath.GearZ, gearZ, 4);
            }
        }

        [Fact]
        public void TheForkSlidesBelowTheBridgeAndThroughItsSleeves()
        {
            Assert.Equal(Tbm.MotoMath.Fork.Slides, Tbm.MotoMath.ForkPiece(-1.17f, -0.48f));   // front fender
            Assert.Equal(Tbm.MotoMath.Fork.Slides, Tbm.MotoMath.ForkPiece(-0.58f, -0.53f));   // its bridge
            Assert.Equal(Tbm.MotoMath.Fork.Leg, Tbm.MotoMath.ForkPiece(-0.82f, 0.12f));
            Assert.Equal(Tbm.MotoMath.Fork.Still, Tbm.MotoMath.ForkPiece(-0.51f, -0.32f));    // sleeve
            Assert.Equal(Tbm.MotoMath.Fork.Still, Tbm.MotoMath.ForkPiece(-0.19f, 0.19f));     // headlamp

            // the bridge stops under the sleeves, and the parted ends stay inside them
            Assert.True(-0.533f + Tbm.MotoMath.ForkBump <= -0.513f);
            Assert.InRange(Tbm.MotoMath.LegSplit + Tbm.MotoMath.ForkDroop, -0.513f, -0.32f);
            Assert.InRange(Tbm.MotoMath.LegSplit + Tbm.MotoMath.ForkBump, -0.513f, -0.32f);
        }

        [Fact]
        public void TheExhaustTremblesAtTheEngineAndNotWhereItRests()
        {
            Assert.Equal(0f, Tbm.MotoMath.Trembles(-1.6f));
            Assert.Equal(0f, Tbm.MotoMath.Trembles(Tbm.MotoMath.ExhaustHeld));
            Assert.Equal(1f, Tbm.MotoMath.Trembles(0f));
            Assert.InRange(Tbm.MotoMath.Trembles(-0.8f), 0.3f, 0.7f);
        }

        [Fact]
        public void TheBlowerBeltRunsForwardOnTopAndBackBelow()
        {
            // a face of the top run whose texture grows forward, and one of the bottom run that does too
            Assert.Equal(1, Tbm.MotoMath.BeltWay(0.6f, -0.3f, 0f, 0.6f, -0.2f, 0.1f, 0.59f, -0.2f, 0.1f));
            Assert.Equal(-1, Tbm.MotoMath.BeltWay(0.509f, -0.333f, 0f, 0.322f, -0.046f, 0.1f, 0.33f, -0.046f, 0.1f));
            Assert.Equal(0, Tbm.MotoMath.BeltWay(0.5f, 0f, 0f, 0.5f, 0f, 0f, 0.5f, 0f, 0f));
            Assert.True(Tbm.MotoMath.Toothed(0.263f, 0.014f));
            Assert.False(Tbm.MotoMath.Toothed(0.263f, 0.497f));
            Assert.True(Tbm.MotoMath.Pulley(0.26f, 0.41f, -0.023f));
            Assert.False(Tbm.MotoMath.Pulley(0.26f, 0.509f, -0.333f));
        }

        [Fact]
        public void ACutTriangleKeepsWhatIsOnOneSide()
        {
            var up = new[] { 0f, 0f, 1f };
            var below = Tbm.MotoMath.Clip(up, 0.25f, true);
            Assert.Equal(new[] { (0, 0, 0f), (1, 1, 0f), (1, 2, 0.25f), (2, 0, 0.75f) }, below);
            var above = Tbm.MotoMath.Clip(up, 0.25f, false);
            Assert.Equal(3, above.Count);
            Assert.Empty(Tbm.MotoMath.Clip(up, 2f, false));
        }

        [Fact]
        public void OnTheLiftTheBackWheelTurnsOnlyAfterTheThrottleOpens()
        {
            Assert.Equal(0f, Tbm.MotoMath.Throttle(1f));
            Assert.Equal(0f, Tbm.MotoMath.Wheel(2.9f));
            Assert.Equal(1f, Tbm.MotoMath.Throttle(5f), 5);
            Assert.Equal(1f, Tbm.MotoMath.Wheel(6f), 5);
            Assert.Equal(0f, Tbm.MotoMath.Throttle(7.5f), 5);
            Assert.InRange(Tbm.MotoMath.Wheel(7.5f), 0.5f, 0.9f);   // still coasting
            Assert.Equal(0f, Tbm.MotoMath.Wheel(9f), 5);
        }

        [Fact]
        public void AChainNeverLooksToGoBackwards()
        {
            Assert.Equal(0.004f, Tbm.MotoMath.Seen(1f, 0.01f), 5);
            Assert.Equal(-0.004f, Tbm.MotoMath.Seen(-1f, 0.01f), 5);
            Assert.Equal(0.001f, Tbm.MotoMath.Seen(0.001f, 0.01f), 5);
        }
    }
}
