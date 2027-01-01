using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class AxleShakeTests
    {
        private static AxleShake After(float seconds, float left, float right, AxleShake axle = null)
        {
            axle = axle ?? new AxleShake();
            for (var t = 0f; t < seconds; t += 0.02f) axle.Step(0.02f, left, right);
            return axle;
        }

        [Fact]
        public void BothTyresPushed_RisesBySpringsAlone()
        {
            var axle = After(5f, 3000f, 3000f);
            Assert.Equal(0.2f, axle.Rise, 3);   // 6000 N on two 15000 N/m springs
            Assert.Equal(0f, axle.Tilt, 4);
        }

        [Fact]
        public void OneTyrePushed_TiltsOnTheInboardSprings()
        {
            var axle = After(8f, 1000f, 0f);
            Assert.True(axle.Left > 0.15f);
            Assert.True(axle.Right < -0.1f);   // springs inboard of the tyres: the other end goes down
        }

        [Fact]
        public void LetGo_SettlesBackAtRest()
        {
            var axle = After(5f, 0f, 0f, After(2f, 1000f, 0f));
            Assert.Equal(0f, axle.Rise, 3);
            Assert.Equal(0f, axle.Tilt, 3);
        }

        [Fact]
        public void HardPush_IsHeldByTheStops()
        {
            var axle = After(5f, 20000f, 20000f);
            Assert.InRange(axle.Left, 0.3f, 0.4f);
        }
    }
}
