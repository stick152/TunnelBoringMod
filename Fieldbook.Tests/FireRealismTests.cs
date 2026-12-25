using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class FireRealismTests
    {
        [Fact]
        public void A_big_tree_goes_on_at_a_fraction_after_its_crown()
        {
            Assert.Equal(1, FireRealism.TreeCurve(20, 40, 200, 8), 3);
            Assert.Equal(FireRealism.ResidualShare, FireRealism.TreeCurve(80, 40, 200, 8), 3);
            Assert.Equal(0, FireRealism.TreeCurve(200, 40, 200, 8), 3);
        }

        [Fact]
        public void Without_a_tail_it_burns_as_before()
        {
            Assert.Equal(44, FireRealism.CrownSeconds(44, 40));
            Assert.Equal(40, FireRealism.CrownSeconds(200, 40));
            Assert.Equal(HeatMath.Curve(35, 40, 8), FireRealism.TreeCurve(35, 40, 40, 8));
        }

        [Fact]
        public void Embers_catch_most_of_what_is_close()
        {
            Assert.Equal(0.85, FireRealism.EmberChance(3), 3);
            Assert.Equal(0.2, FireRealism.EmberChance(16), 3);
            Assert.Equal(0, FireRealism.EmberChance(17));
        }

        [Fact]
        public void Saplings_burn_up()
        {
            Assert.Equal(0, FireRealism.ResidualHours(5));
            Assert.Equal(0.75, FireRealism.ResidualHours(20), 3);
            Assert.Equal(1.5, FireRealism.ResidualHours(48), 3);
        }
    }
}
