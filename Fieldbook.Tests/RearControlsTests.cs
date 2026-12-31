using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class RearControlsTests
    {
        private static (float, float, float, float) Work(bool iso, float leftX, float leftY, float rightX, float rightY)
        {
            RearControls.Levers(leftX, leftY, rightX, rightY, out var one, out var two, out var three, out var four);
            RearControls.Work(iso, one, two, three, four, out var swing, out var boom, out var stick, out var curl);
            return (swing, boom, stick, curl);
        }

        [Fact]
        public void TheBackhoePatternHasTheBoomOnTheLeftAndTheStickOnTheRight()
        {
            Assert.Equal((1f, 0f, 0f, 0f), Work(false, -1f, 0f, 0f, 0f));   // left hand left: swing left
            Assert.Equal((0f, 1f, 0f, 0f), Work(false, 0f, 1f, 0f, 0f));    // left hand forward: boom down
            Assert.Equal((0f, 0f, 1f, 0f), Work(false, 0f, 0f, 0f, 1f));    // right hand forward: stick out
            Assert.Equal((0f, 0f, 0f, 1f), Work(false, 0f, 0f, -1f, 0f));   // right hand left: curl
        }

        [Fact]
        public void TheExcavatorPatternSwapsBoomAndStick()
        {
            Assert.Equal((0f, 0f, 1f, 0f), Work(true, 0f, 1f, 0f, 0f));
            Assert.Equal((0f, 1f, 0f, 0f), Work(true, 0f, 0f, 0f, 1f));
            Assert.Equal(Work(false, -1f, 0f, -1f, 0f), Work(true, -1f, 0f, -1f, 0f));
        }

        [Fact]
        public void TheMouseBuildsUpStaysAndStopsAtFull()
        {
            var at = RearControls.Push(0f, 6f, 12f);
            Assert.Equal(0.5f, at);
            Assert.Equal(0.5f, RearControls.Push(at, 0f, 12f));
            Assert.Equal(1f, RearControls.Push(at, 100f, 12f));
            Assert.Equal(-1f, RearControls.Push(at, -100f, 12f));
        }

        [Fact]
        public void TheDeadZoneEndsAtNothingAndStillReachesFull()
        {
            Assert.Equal(0f, RearControls.Dead(0.05f, 0.08f));
            Assert.Equal(1f, RearControls.Dead(1f, 0.08f), 5);
            Assert.Equal(-1f, RearControls.Dead(-1f, 0.08f), 5);
        }
    }
}
