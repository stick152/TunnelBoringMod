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
    [InlineData("Mwood_regular", "burntWoodBlock1", Fuel.Burnt)]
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

    [Fact]
    public void AFencePassesItOnAlongItsLengthEvenFromAShortBurn()
    {
        // The shortest a wooden block burns at the 60 minute day, taken a second at a time as the fire does.
        var life = HeatMath.OnGameClock(BuildingFireMath.BurnMinutes(Fuel.Wood) / 60, 60) * 0.8;
        var progress = 0.0;
        for (var age = 1; age < life; age++)
        {
            var flux = HeatMath.Contact * BuildingFireMath.Heat(1, 0, 0) * HeatMath.Curve(age, life, 8);
            progress += HeatMath.Progress(HeatMath.Timber, flux, 1);
        }

        Assert.True(progress >= 1, $"only {progress:0.00} of the way");
    }

    [Fact]
    public void AFenceLitAtTheTopBurnsDownToTheBottom()
    {
        var life = HeatMath.OnGameClock(BuildingFireMath.BurnMinutes(Fuel.Wood) / 60, 60) * 0.8;
        var progress = 0.0;
        for (var age = 1; age < life; age++)
        {
            progress += HeatMath.Progress(HeatMath.Timber, HeatMath.Contact * BuildingFireMath.Heat(0, -1, 0, true) * HeatMath.Curve(age, life, 8), 1);
        }

        Assert.True(progress >= 1, $"only {progress:0.00} of the way");
        Assert.True(BuildingFireMath.Heat(0, -1, 0) < BuildingFireMath.Heat(1, 0, 0));   // slower down than sideways
    }

    [Theory]
    [InlineData(1, -1, false)]   // down a roof slope
    [InlineData(1, 1, false)]    // and up it
    [InlineData(0, -1, false)]
    [InlineData(0, -1, true)]    // falling onto what is below
    public void OneBurningWoodBlockLightsAlongASlopeAndBelow(int x, int y, bool dropped)
    {
        var share = dropped ? BuildingFireMath.DropShare : BuildingFireMath.Heat(x, y, 0);
        var life = HeatMath.OnGameClock(BuildingFireMath.BurnMinutes(Fuel.Wood) / 60, 60) * 0.8;
        var progress = 0.0;
        for (var age = 1; age < life; age++)
        {
            progress += HeatMath.Progress(HeatMath.Timber, HeatMath.Contact * share * HeatMath.Curve(age, life, 8), 1);
        }

        Assert.True(progress >= 1, $"only {progress:0.00} of the way");
    }

    [Fact]
    public void FencesBurnAwayAndWallsMayStay()
    {
        Assert.True(BuildingFireMath.BurnsAway("woodShapes:fence"));
        Assert.True(BuildingFireMath.BurnsAway("woodShapes:fenceBroken2"));
        Assert.True(BuildingFireMath.BurnsAway("woodShapes:pole"));
        Assert.False(BuildingFireMath.BurnsAway("woodShapes:plate"));
        Assert.False(BuildingFireMath.BurnsAway("woodShapes:cube"));
    }

    [Fact]
    public void OnlyShapesTheGameHasABurntModelForAreSwapped()
    {
        Assert.Equal("burntWoodBlock1", BuildingFireMath.BurntVariant("woodShapes:cube", 0));
        Assert.Equal("burntWoodBlock6", BuildingFireMath.BurntVariant("woodShapes:cube", 0.999));
        Assert.Equal("burntWoodWedge7", BuildingFireMath.BurntVariant("woodShapes:wedge60", 0.5));
        Assert.Null(BuildingFireMath.BurntVariant("woodShapes:plate", 0.5));
    }

    [Fact]
    public void BurntWoodCatchesSoonerThanSoundWood()
    {
        Assert.True(BuildingFireMath.TorchChance(Fuel.Burnt) > BuildingFireMath.TorchChance(Fuel.Wood));
        Assert.True(HeatMath.SecondsToLight(HeatMath.CharredWood, 20) < HeatMath.SecondsToLight(HeatMath.Timber, 20));
        Assert.True(BuildingFireMath.BurnMinutes(Fuel.Burnt) < BuildingFireMath.BurnMinutes(Fuel.Wood));
    }
}
