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
        public void BigOaksAndBarePinesAreTheHardOnes()
        {
            Assert.True(FireMath.NeedsHeat("treeMountainPine27m", 20));
            Assert.True(FireMath.NeedsHeat("treeOakLrg01", 20));
            Assert.False(FireMath.NeedsHeat("treeFirLrg01", 20));
            Assert.False(FireMath.NeedsHeat("treeOakSml01", 7));
            Assert.False(FireMath.NeedsHeat("treeOakMed01", 15));
            Assert.Equal(0, FireMath.SpotChance(1));
            Assert.True(FireMath.SpotChance(8) > 0);
        }

        [Theory]
        [InlineData("treeMountainPine48m", 20, 48)]
        [InlineData("treePlantedMountainPine1m", 2, 1)]
        [InlineData("treeFirLrg01", 20, 20)]
        public void TallnessFromTheName(string name, int block, int metres)
        {
            Assert.Equal(metres, FireMath.Metres(name, block));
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

        [Fact]
        public void FireRunsUphillAndDownwind()
        {
            Assert.Equal(1, FireMath.SlopeFactor(0, 8), 6);
            Assert.Equal(2, FireMath.SlopeFactor(10 * System.Math.Tan(System.Math.PI / 18), 10), 6);
            Assert.True(FireMath.SlopeFactor(-4, 8) < 1);
            Assert.Equal(4, FireMath.SlopeFactor(40, 6));
            Assert.True(FireMath.WindFactor(0.5, 1) > 1);
            Assert.True(FireMath.WindFactor(0.5, -1) < 1);
            Assert.Equal(1, FireMath.WindFactor(0, 1), 6);
            Assert.Equal(1, FireMath.WindStretch(1, -1), 6);
            Assert.InRange(FireMath.WindBearing(12345.6), 0, 360);
        }

        [Fact]
        public void CrownsThatMeetPassFlame()
        {
            const string tall = "treeMountainPine27m";
            Assert.True(FireMath.CrownsTouch(tall, 20, tall, 20, 5, 0, 1));
            Assert.False(FireMath.CrownsTouch(tall, 20, tall, 20, 9, 0, 1));                 // too far apart
            Assert.False(FireMath.CrownsTouch("treeFir05m", 5, tall, 20, 2, 0, 1));          // flames end below the branches
            Assert.False(FireMath.CrownsTouch("treeDeadPineLeaf", 1, tall, 20, 1, 0, 1));    // grass has no crown
            Assert.True(FireMath.CrownsTouch("treeOakLrg01", 20, "treeOakLrg01", 20, 10, 0, 1));   // big oaks' wide crowns meet
            Assert.Equal(0, FireMath.CrownGap(tall, 20, tall, 20, 0));
        }

        [Fact]
        public void RainStopsIt()
        {
            Assert.Equal(1, FireMath.RainFactor(0), 6);
            Assert.Equal(0, FireMath.RainFactor(0.8), 6);
            Assert.True(FireMath.DouseChance(true, 0.4) > 0);
            Assert.Equal(0, FireMath.DouseChance(false, 0.4));
            Assert.True(FireMath.DouseChance(false, 0.9) > 0);
        }

        [Fact]
        public void TinderAlwaysTakesATorch()
        {
            Assert.True(FireMath.IsTinder("treeJuniper4m", 4));
            Assert.True(FireMath.IsTinder("tbmSownPine1m", 2));
            Assert.False(FireMath.IsTinder("treeMountainPine19m", 19));
            Assert.False(FireMath.IsTinder("treePlantedOak1m", 2));
            Assert.Equal(1, FireMath.TorchChance("treeJuniper4m", 4));
        }

        [Fact]
        public void AShovelPutsOutWhatIsSmallAndNoBiggerThing()
        {
            Assert.Equal(1, FireMath.ShovelStrokes("treePlainsGrass", 1));
            Assert.Equal(3, FireMath.ShovelStrokes("treeJuniper4m", 4));
            Assert.Equal(3, FireMath.ShovelStrokes("treeMountainPine6m", 4));
            Assert.Equal(0, FireMath.ShovelStrokes("treeMountainPine12m", 12));
            Assert.Equal(0, FireMath.ShovelStrokes("resourceWood", 1));
        }

        [Fact]
        public void BurntWoodPilesUpAsATreeBurns()
        {
            Assert.Equal(0, FireMath.PilesBy(4, 1));
            Assert.Equal(0, FireMath.PilesBy(31, 0.3));
            Assert.Equal(2, FireMath.PilesBy(31, 0.55));
            Assert.Equal(5, FireMath.PilesBy(31, 0.9));
            Assert.Equal(1, FireMath.PilesBy(10, 0.95));
            Assert.Equal(3, FireMath.PilesBy(21, 1.2));
        }
    }
}
