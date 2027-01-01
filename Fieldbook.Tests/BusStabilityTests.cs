using TunnelBoringMod;
using Xunit;
using Xunit.Abstractions;

namespace Fieldbook.Tests
{
    public class BusStabilityTests
    {
        private readonly ITestOutputHelper output;

        public BusStabilityTests(ITestOutputHelper output) => this.output = output;

        // Gattis, Nelson and Tubbs (1998), average school bus speeds and times from a stop
        [Theory]
        [InlineData(6.97f, 5.1f)]
        [InlineData(11.89f, 14.0f)]
        [InlineData(14.75f, 21.6f)]
        [InlineData(17.19f, 27.9f)]
        [InlineData(18.89f, 33.4f)]
        public void Pulls_away_like_the_timed_buses(float speed, float seconds)
        {
            float v = 0f, t = 0f;
            while (v < speed && t < 100f)
            {
                v += BusStability.Push(v, 0f) / BusStability.Mass * 0.02f;
                t += 0.02f;
            }

            output.WriteLine($"{speed} m/s in {t:0.0} s, timed {seconds}");
            Assert.InRange(t, seconds * 0.88f, seconds * 1.12f);
        }

        [Fact]
        public void The_engine_can_still_climb_a_one_in_ten_from_a_stop_and_still_pull_at_its_top_speed()
        {
            Assert.True(BusStability.Push(0f, 0.1f) / BusStability.Mass - 9.81f * 0.1f > 1.4f);
            Assert.True(BusStability.Push(BusStability.Top, 0f) > 0f);
            // a pitch into a pothole must not take the push away
            Assert.Equal(BusStability.Push(4.5f, 0f), BusStability.Push(4.5f, -0.062f));
        }
    }
}
