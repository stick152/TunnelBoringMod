using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class SoilForceTests
    {
        [Fact]
        public void BlocksAreSortedIntoSoils()
        {
            Assert.Same(SoilForce.Sand, SoilForce.Of("terrSand"));
            Assert.Same(SoilForce.WeakRock, SoilForce.Of("terrSandStone"));
            Assert.Same(SoilForce.WeakRock, SoilForce.Of("terrOreCoal"));
            Assert.Same(SoilForce.Rock, SoilForce.Of("terrStone"));
            Assert.Same(SoilForce.Rock, SoilForce.Of("terrOreIron"));
            Assert.Same(SoilForce.Gravel, SoilForce.Of("terrDestroyedStone"));
            foreach (var soft in new[] { "terrDirt", "terrTopSoil", "terrForestGround", "terrBurntForestGround", "terrDesertGround", "terrainFiller" })
                Assert.Same(SoilForce.Topsoil, SoilForce.Of(soft));
        }

        [Fact]
        public void TheBucketCutsSoilAndNotRock()
        {
            foreach (var soil in new[] { SoilForce.Sand, SoilForce.Topsoil, SoilForce.Gravel, SoilForce.Snow }) Assert.True(SoilForce.Cuts(soil), soil.Name);
            Assert.True(SoilForce.Cuts(SoilForce.WeakRock));   // jointed in the ground: rippable
            Assert.InRange(SoilForce.Cut(SoilForce.WeakRock, SoilForce.Shave, SoilForce.BucketWide), 10, 40);
            Assert.False(SoilForce.Cuts(SoilForce.Rock));
        }

        [Fact]
        public void SidewaysOnlyShiftsLooseOrShallowSoil()
        {
            var swing = SoilForce.Swing(6);
            Assert.True(SoilForce.Side(SoilForce.Sand, 0.3) < swing);
            Assert.True(SoilForce.Side(SoilForce.Topsoil, 0.15) < swing);
            Assert.True(SoilForce.Side(SoilForce.Topsoil, 0.3) > swing);
            Assert.True(SoilForce.Side(SoilForce.Sand, 1) > swing);
        }

        [Fact]
        public void ASwingPivotsTheTracksOnlyWhenTheyHaveLittleGrip()
        {
            Assert.True(SoilForce.Pivot(SoilForce.Topsoil, 0) > SoilForce.SwingTorque);
            Assert.True(SoilForce.Pivot(SoilForce.Snow, 0) < SoilForce.SwingTorque);
            Assert.True(SoilForce.Pivot(SoilForce.Topsoil, 0.6) < SoilForce.SwingTorque);
        }
    }
}
