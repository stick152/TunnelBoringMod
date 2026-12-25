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
    public void AWallBesideASofaAndTheNextWallBothCatch()
    {
        // Flames on the block beside, at the usual 60 minute day: it has to light well inside the time the first one burns.
        var flux = HeatMath.Contact * BuildingFireMath.Heat(1, 0, 0);
        var wall = HeatMath.SecondsToLight(HeatMath.Timber, flux);
        Assert.True(wall < HeatMath.OnGameClock(BuildingFireMath.BurnMinutes(Fuel.Soft) / 60, 60) * 1.5);
        Assert.True(wall < HeatMath.OnGameClock(BuildingFireMath.BurnMinutes(Fuel.Wood) / 60, 60) * 0.8);
    }
}
