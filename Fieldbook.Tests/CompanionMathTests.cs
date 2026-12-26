using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class CompanionMathTests
    {
        private static bool Move(CompanionMood mood, CompanionSpot now, bool walking = false, bool looked = false, bool moving = false)
        {
            return CompanionMath.ShouldMove(mood, now, CompanionMath.Stations(mood, 1)[0], moving, walking, looked);
        }

        [Theory]
        [InlineData(CompanionMood.Working)]
        [InlineData(CompanionMood.Fighting)]
        public void Busy_stations_are_behind_and_above(CompanionMood mood)
        {
            var first = CompanionMath.Stations(mood, 1)[0];
            Assert.True(first.Up > 1f);
            foreach (var s in CompanionMath.Stations(mood, -1))
            {
                Assert.True(s.Angle >= CompanionMath.BusyAngle);
            }
        }

        [Fact]
        public void In_front_while_mining_it_moves_even_if_looked_at()
        {
            Assert.True(Move(CompanionMood.Working, new CompanionSpot(0f, 2f, 0f), looked: true));
        }

        [Fact]
        public void Once_the_button_is_let_go_it_waits_to_be_turned_to()
        {
            var station = CompanionMath.Stations(CompanionMood.Working, 1)[0];
            var inFront = new CompanionSpot(0f, 3f, 0.5f);
            Assert.False(CompanionMath.ShouldMove(CompanionMood.Working, inFront, station, false, false, false, working: false));
            Assert.False(CompanionMath.ShouldMove(CompanionMood.Working, inFront, station, true, false, false, working: false));
            Assert.True(CompanionMath.ShouldMove(CompanionMood.Working, new CompanionSpot(0f, 1f, 0f), station, false, false, false, working: false));
            Assert.True(CompanionMath.ShouldMove(CompanionMood.Fighting, inFront, CompanionMath.Stations(CompanionMood.Fighting, 1)[0], false, false, false, working: false));
        }

        [Fact]
        public void Well_behind_while_mining_it_holds()
        {
            Assert.False(Move(CompanionMood.Working, new CompanionSpot(-1f, -3f, 0.5f)));
        }

        [Fact]
        public void Calm_it_can_be_walked_up_to()
        {
            Assert.False(Move(CompanionMood.Calm, new CompanionSpot(0f, 1f, 0f), walking: true, looked: true));
        }

        [Fact]
        public void Calm_and_standing_still_it_stays_put_when_the_owner_turns()
        {
            Assert.False(Move(CompanionMood.Calm, new CompanionSpot(1f, 2.5f, 0f)));
        }

        [Fact]
        public void Calm_it_moves_out_of_the_way_of_a_walking_owner_and_out_of_their_face()
        {
            Assert.True(Move(CompanionMood.Calm, new CompanionSpot(0f, 3f, 0f), walking: true));
            Assert.True(Move(CompanionMood.Calm, new CompanionSpot(0f, 1f, 0f)));
        }

        [Fact]
        public void Once_moving_it_carries_on_until_it_arrives()
        {
            Assert.True(Move(CompanionMood.Working, new CompanionSpot(1.5f, -2f, 1f), moving: true));
            Assert.False(Move(CompanionMood.Working, new CompanionSpot(1.5f, -3.5f, 1.4f), moving: true));
        }

        [Fact]
        public void From_the_front_it_goes_round_the_side_and_then_straight_back()
        {
            var station = CompanionMath.Stations(CompanionMood.Working, 1)[0];
            Assert.True(CompanionMath.CrossesOwner(new CompanionSpot(0f, 2f, 0f), station));
            Assert.False(CompanionMath.CrossesOwner(new CompanionSpot(2.2f, 0f, 0f), station));
        }

        [Fact]
        public void A_threat_beats_work()
        {
            Assert.Equal(CompanionMood.Fighting, CompanionMath.Mood(true, true));
            Assert.Equal(CompanionMood.Working, CompanionMath.Mood(true, false));
            Assert.Equal(CompanionMood.Calm, CompanionMath.Mood(false, false));
        }
    }
}
