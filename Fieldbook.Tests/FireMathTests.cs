using TunnelBoringMod;
using Xunit;

namespace Fieldbook.Tests
{
    public class FireMathTests
    {
        [Theory]
        [InlineData("treeMountainPine27m", FireMath.Fuel.Conifer)]
        [InlineData("treeFirLrg01", FireMath.Fuel.Conifer)]
        [InlineData("tbmSownPine1m", FireMath.Fuel.Conifer)]
        [InlineData("treeOakLrg01", FireMath.Fuel.Broadleaf)]
        [InlineData("treeMountainPineDry21m", FireMath.Fuel.DeadWood)]
        [InlineData("treeJuniper4m", FireMath.Fuel.Brush)]
        [InlineData("treeDeadPineLeaf", FireMath.Fuel.DryGrass)]
        [InlineData("treeBrownGrassDiagonal", FireMath.Fuel.DryGrass)]
        [InlineData("treeTallGrassDiagonal", FireMath.Fuel.GreenGrass)]
        [InlineData("treeShortGrass", FireMath.Fuel.GreenGrass)]
        [InlineData("treePineBurntLrg", FireMath.Fuel.None)]
        [InlineData("treeCactus01", FireMath.Fuel.None)]
        [InlineData("terrForestGround", FireMath.Fuel.None)]
        public void FuelByName(string name, FireMath.Fuel fuel)
        {
            Assert.Equal(fuel, FireMath.FuelOf(name));
        }

        [Fact]
        public void ATorchStrugglesWithBareTrunksAndOaksButTakesSaplings()
        {
            Assert.True(FireMath.TorchChance("treePlantedMountainPine1m", 2) > FireMath.TorchChance("treeMountainPine12m", 12));
            Assert.True(FireMath.TorchChance("treeMountainPine12m", 12) > FireMath.TorchChance("treeFirLrg01", 20));
            Assert.True(FireMath.TorchChance("treeFirLrg01", 20) > 5 * FireMath.TorchChance("treeMountainPine48m", 20));
            Assert.True(FireMath.TorchChance("treeFirLrg01", 20) > 5 * FireMath.TorchChance("treeOakLrg01", 20));
        }

        [Fact]
        public void BareTrunksAndBigOaksTakeTheHeatOfSeveralConifers()
        {
            Assert.Equal(0, FireMath.SpreadChance(FireMath.Fuel.DryGrass, FireMath.Fuel.Conifer, "treeMountainPine48m", 1, 2.5));
            Assert.True(FireMath.NeedsHeat("treeMountainPine27m", 20));
            Assert.True(FireMath.NeedsHeat("treeOakLrg01", 20));
            Assert.False(FireMath.NeedsHeat("treeFirLrg01", 20));
            Assert.False(FireMath.NeedsHeat("treePlantedOak1m", 2));
            Assert.False(FireMath.NeedsHeat("treeOakSml01", 7));
            Assert.False(FireMath.NeedsHeat("treeOakMed01", 15));
            Assert.True(FireMath.SpreadChance(FireMath.Fuel.Conifer, FireMath.Fuel.Broadleaf, "treeOakSml01", 4, 15)
                > 5 * FireMath.SpreadChance(FireMath.Fuel.DryGrass, FireMath.Fuel.Broadleaf, "treeOakSml01", 1, 2.5));
            Assert.Equal(0, FireMath.SpotChance(2));
            Assert.True(FireMath.SpotChance(8) > 0);
            Assert.False(FireMath.GivesHeat(FireMath.Fuel.DryGrass, "treeBrownGrassDiagonal"));
            Assert.Equal(0, FireMath.HeatChance(FireMath.Fuel.Conifer, 2));
            Assert.True(FireMath.HeatChance(FireMath.Fuel.Conifer, 3) > 0);
            Assert.Equal(0, FireMath.HeatChance(FireMath.Fuel.Broadleaf, 4));
            Assert.True(FireMath.HeatChance(FireMath.Fuel.Broadleaf, 6) > 0);
        }

        [Theory]
        [InlineData("treeMountainPine48m", 20, 48)]
        [InlineData("treePlantedMountainPine1m", 2, 1)]
        [InlineData("treeFirLrg01", 20, 20)]
        public void TallnessFromTheName(string name, int block, int metres)
        {
            Assert.Equal(metres, FireMath.Metres(name, block));
        }

        [Fact]
        public void DryGrassCarriesFireFarBetterThanGreen()
        {
            Assert.True(FireMath.SpreadChance(FireMath.Fuel.DryGrass, FireMath.Fuel.DryGrass, "treeBrownGrassDiagonal", 1, 2.5)
                > 5 * FireMath.SpreadChance(FireMath.Fuel.DryGrass, FireMath.Fuel.GreenGrass, "treeShortGrass", 1, 2.5));
        }

        [Fact]
        public void NeedleLitterSitsBetweenGreenAndDry()
        {
            var green = FireMath.SpreadChance(FireMath.Fuel.DryGrass, FireMath.Fuel.GreenGrass, "treeShortGrass", 1, 2.5);
            var dry = FireMath.SpreadChance(FireMath.Fuel.DryGrass, FireMath.Fuel.DryGrass, "treeBrownGrassDiagonal", 1, 2.5);
            var litter = FireMath.LitterChance(1, 2.5);
            Assert.True(green < litter && litter < dry / 5);
        }

        [Fact]
        public void NothingCatchesBeyondReach()
        {
            var reach = FireMath.Reach(FireMath.Fuel.Conifer, 27);
            Assert.True(FireMath.SpreadChance(FireMath.Fuel.Conifer, FireMath.Fuel.Conifer, "treeFirLrg01", reach, reach) > 0);
            Assert.Equal(0, FireMath.SpreadChance(FireMath.Fuel.Conifer, FireMath.Fuel.Conifer, "treeFirLrg01", reach + 0.1, reach));
        }

        [Theory]
        [InlineData("treeFirLrg01", 20, "treePineBurntFullMed")]
        [InlineData("treeMountainPine31m", 20, "treePineBurntFullMed")]
        [InlineData("treeMountainPine48m", 20, "treePineBurntLrg")]
        [InlineData("treeMountainPine27m", 20, "treePineBurntMed")]
        [InlineData("treeMountainPine12m", 12, null)]
        [InlineData("treeOakLrg01", 20, "treeBurntMaple04")]
        public void WhatIsLeftStanding(string name, int height, string left)
        {
            Assert.Equal(left, FireMath.BurntTree(name, height));
        }
    }
}
