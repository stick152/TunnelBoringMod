using Fieldbook;
using Xunit;

namespace Fieldbook.Tests
{
    public class BatteryTests
    {
        private static float RunFor(float used, float capacity, float minutes, float seconds)
        {
            for (var t = 0f; t < seconds; t += 1f)
            {
                used = BatteryMath.Drain(used, capacity, minutes, 1f);
            }

            return used;
        }

        [Fact]
        public void Tier1HoldsLessAndRunsShorterThanTier6()
        {
            Assert.Equal(5000f, BatteryMath.Capacity(1));
            Assert.Equal(10000f, BatteryMath.Capacity(6));
            Assert.Equal(30f, BatteryMath.Minutes(1));
            Assert.Equal(90f, BatteryMath.Minutes(6));
            Assert.True(BatteryMath.Capacity(3) > BatteryMath.Capacity(2));
            Assert.Equal(BatteryMath.Capacity(1), BatteryMath.Capacity(0)); // an unset quality counts as tier 1
        }

        [Theory]
        [InlineData(1)]
        [InlineData(3)]
        [InlineData(6)]
        public void AFullBatteryRunsExactlyItsMinutes(int quality)
        {
            var cap = BatteryMath.Capacity(quality);
            var min = BatteryMath.Minutes(quality);
            var half = RunFor(0f, cap, min, min * 30f);
            Assert.InRange(BatteryMath.Level(half, cap), 0.499f, 0.501f);
            var end = RunFor(0f, cap, min, min * 60f);
            Assert.Equal(0f, BatteryMath.Level(end, cap), 3);
        }

        [Fact]
        public void DrainStopsAtEmpty()
        {
            var cap = BatteryMath.Capacity(1);
            Assert.Equal(cap, RunFor(0f, cap, 30f, 30f * 60f * 3f));
        }

        [Fact]
        public void ChargeNeverMovesMoreThanNeededOrHeld()
        {
            var bank = new[] { 5000f };
            Assert.Equal(1200f, BatteryMath.Draw(1200f, bank));
            Assert.Equal(3800f, bank[0]);

            var small = new[] { 300f };
            Assert.Equal(300f, BatteryMath.Draw(1200f, small)); // not enough: all it has
            Assert.Equal(0f, small[0]);
            Assert.Equal(0f, BatteryMath.Draw(0f, new[] { 100f })); // nothing needed
            Assert.Equal(0f, BatteryMath.Draw(100f, new[] { 0f, -5f })); // empty or odd sources give nothing
        }

        [Fact]
        public void ChargeTakesFromOneSourceThenTheNext()
        {
            var bank = new[] { 100f, 0f, 400f };
            Assert.Equal(350f, BatteryMath.Draw(350f, bank));
            Assert.Equal(new[] { 0f, 0f, 150f }, bank);
        }

        // The scenario from the play-test: one tier 1 battery in the bank, the laptop run nearly flat, recharged; run until it needs charging again; recharge when the bank cannot fill it.
        [Fact]
        public void NearEmptyRechargeThenRunDownThenAShortRecharge()
        {
            var cap = BatteryMath.Capacity(1);
            var min = BatteryMath.Minutes(1);
            var bank = new[] { cap }; // a full tier 1 car battery in the bank

            var used = RunFor(0f, cap, min, min * 60f * 0.98f); // run to 2%
            Assert.InRange(BatteryMath.Level(used, cap), 0.019f, 0.021f);

            var moved = BatteryMath.Draw(used, bank); // first recharge: the bank has plenty
            used -= moved;
            Assert.Equal(1f, BatteryMath.Level(used, cap), 3);
            Assert.InRange(bank[0], 0.09f * cap * 0.2f, 0.021f * cap); // the bank gave about 98% of one battery, so about 2% is left

            used = RunFor(used, cap, min, min * 60f * 2f); // run it flat
            Assert.Equal(0f, BatteryMath.Level(used, cap), 3);

            moved = BatteryMath.Draw(used, bank); // needs a full battery, the bank holds only 2%
            used -= moved;
            Assert.InRange(BatteryMath.Level(used, cap), 0.019f, 0.021f); // laptop gets what was left
            Assert.Equal(0f, bank[0], 3);

            Assert.Equal(0f, BatteryMath.Draw(used, bank)); // and the next try finds nothing to give
        }
    }
}
