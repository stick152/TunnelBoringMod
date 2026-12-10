using Fieldbook;
using Xunit;

namespace Fieldbook.Tests
{
    public class AttackTests
    {
        [Fact]
        public void OffNeverHurtsOrReacts()
        {
            Assert.False(AttackRule.Hurt(AttackMode.Off, 100, 50));
            Assert.False(AttackRule.Reacts(AttackMode.Off, 100, 100, 50, 100));
        }

        [Fact]
        public void AlertOnlyNeverActs()
        {
            Assert.True(AttackRule.Hurt(AttackMode.Alert, 100, 90));
            Assert.False(AttackRule.Reacts(AttackMode.Alert, 100, 100, 90, 100));
        }

        [Fact]
        public void NoDamageNoReaction()
        {
            Assert.False(AttackRule.Reacts(AttackMode.Lower, 100, 80, 80, 100));
            Assert.False(AttackRule.Reacts(AttackMode.Lower, 100, 80, 90, 100)); // healed
            Assert.False(AttackRule.Reacts(AttackMode.Lower, 100, -1, 90, 100)); // nothing known yet
        }

        [Fact]
        public void HundredPercentMeansAnyDamage() => Assert.True(AttackRule.Reacts(AttackMode.ShutDown, 100, 102, 101, 102));

        [Fact]
        public void ThresholdIsHealthLeftAfterTheHit()
        {
            Assert.False(AttackRule.Reacts(AttackMode.Lower, 50, 100, 60, 100)); // still 60% left
            Assert.True(AttackRule.Reacts(AttackMode.Lower, 50, 100, 50, 100));  // down to 50%
            Assert.True(AttackRule.Reacts(AttackMode.Lower, 50, 60, 30, 100));
        }

        [Fact]
        public void ThresholdScalesWithMaxHealth()
        {
            Assert.True(AttackRule.Reacts(AttackMode.Lower, 50, 140, 100, 200));
            Assert.False(AttackRule.Reacts(AttackMode.Lower, 50, 140, 101, 200));
        }
    }
}
