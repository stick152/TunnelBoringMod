using TunnelBoringMod;
using Xunit;
using Fuel = TunnelBoringMod.BuildingFireMath.Fuel;

public class BuildingFireMathTests
{
    [Theory]
    [InlineData("Mfurniture", "sectionalPlaidCouchSofaMiddle", Fuel.Soft)]
    [InlineData("MclothStable", "curtainDrapesFullTopWhite", Fuel.Soft)]
    [InlineData("Mwood_weak_shapes", "frameShapes:cube", Fuel.Wood)]
    [InlineData("MwoodReinforced", "cntWoodenChestClosed", Fuel.Tough)]
    [InlineData("Mmetal_weak", "cntStoveOldVer1Closed", Fuel.Appliance)]
    [InlineData("Mmetal", "cntRetroFridgeVer1Closed", Fuel.Appliance)]
    [InlineData("Mconcrete_shapes", "concreteShapes:cube", Fuel.None)]
    [InlineData("Mwood_regular", "burntWoodBlock1", Fuel.None)]
    [InlineData("MtreeWoodSmall", "treeDeadTree01", Fuel.None)]
    [InlineData("Mwood_regular", "terrDestroyedWoodDebris", Fuel.None)]
    public void WhatBurns(string material, string name, Fuel fuel)
    {
        Assert.Equal(fuel, BuildingFireMath.Of(material, name));
    }

    [Fact]
    public void ATorchNeverLightsAnApplianceAndFlamesClimbFastest()
    {
        Assert.Equal(0, BuildingFireMath.TorchChance(Fuel.Appliance));
        Assert.True(BuildingFireMath.Heat(0, 1, 0) > BuildingFireMath.Heat(1, 0, 0));
        Assert.True(BuildingFireMath.Heat(1, 0, 0) > BuildingFireMath.Heat(0, -1, 0));
        Assert.Equal(0, BuildingFireMath.Heat(2, 0, 2));
    }

    [Fact]
    public void AHouseAlightTakesANearbyTreeButASofaDoesNot()
    {
        Assert.Equal(0, BuildingFireMath.RadiantChance(3 * BuildingFireMath.Radiance(2)));
        var house = 100 * BuildingFireMath.Radiance(10);
        Assert.True(BuildingFireMath.RadiantChance(house) > 0.1);
        Assert.True(BuildingFireMath.RadiantSources(house) > 4);
        Assert.Equal(0, BuildingFireMath.Radiance(BuildingFireMath.RadiantRange + 1));
    }

    [Fact]
    public void AWallBesideASofaAndTheNextWallBothCatch()
    {
        var wall = BuildingFireMath.Needs(Fuel.Wood);
        Assert.True(BuildingFireMath.Heat(1, 0, 0) * (BuildingFireMath.BurnSeconds(Fuel.Soft) * 0.8 - BuildingFireMath.SpreadDelay(Fuel.Soft)) > wall);
        Assert.True(BuildingFireMath.Heat(1, 0, 0) * (BuildingFireMath.BurnSeconds(Fuel.Wood) * 0.8 - BuildingFireMath.SpreadDelay(Fuel.Wood)) > wall);
    }
}
