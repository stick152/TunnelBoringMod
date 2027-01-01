using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class TractorStabilityTests
    {
        private const float Wheelbase = 2.74f, Axle = 0.75f, Inertia = 2960f;

        [Fact]
        public void TheDrawbarSpinsTheWheelsBeforeTheFrontLifts()
        {
            Assert.True(TractorStability.LiftingPull(0.45f, Wheelbase) > TractorStability.Traction(TractorStability.Grip));
        }

        [Fact]
        public void AHighHitchLiftsTheFrontEvenWithSpinningTyres()
        {
            Assert.True(TractorStability.LiftingPull(1.5f, Wheelbase) < TractorStability.Traction(TractorStability.SpinGrip));
        }

        [Fact]
        public void TheEngineCanUseAllTheTyresHave()
        {
            Assert.True(2f * TractorStability.RearTorque / 0.63f > TractorStability.Traction(TractorStability.Grip) * 0.9f);
        }

        [Fact]
        public void FromAHighHitchItGoesInAboutThreeQuartersOfASecond()
        {
            var time = TractorStability.TimeToNoReturn(TractorStability.Traction(TractorStability.Grip), 1.5f, Wheelbase, Axle, Inertia);
            Assert.InRange(time, 0.5f, 1.1f);
        }

        [Fact]
        public void FromTheDrawbarItStaysDown()
        {
            Assert.True(TractorStability.TimeToNoReturn(TractorStability.Traction(TractorStability.Grip), 0.45f, Wheelbase, Axle, Inertia) < 0f);
        }

        [Theory]
        [InlineData(6f, 0f, 1f)]
        [InlineData(6f, 5.6f, 0.5f)]
        [InlineData(6f, 7f, 0f)]
        public void TheGovernorEasesOffAtTheSetSpeed(float set, float wheel, float share)
        {
            Assert.Equal(share, TractorStability.Load(set, wheel), 3);
        }
    }
}
