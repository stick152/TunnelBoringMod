using TunnelBoringMod;
using Xunit;

public class WreckMathTests
{
    [Theory]
    [InlineData("Mwood_weak_shapes", true)]
    [InlineData("Mbrick", true)]
    [InlineData("Mglass", true)]
    [InlineData("MglassBulletproof", false)]
    [InlineData("Mconcrete", false)]
    [InlineData("Msteel_shapes", false)]
    [InlineData("Mmetal_hard", false)]
    [InlineData("Mmetal_shapes", true)]   // corrugated sheet
    [InlineData("Mdirt", false)]
    [InlineData(null, false)]
    public void BucketTakesOnlyLightBuilding(string material, bool wrecks) => Assert.Equal(wrecks, WreckMath.BucketWrecks(material));

    [Fact]
    public void WoodGivesSoonerThanBrickAndConcreteNever()
    {
        var wood = WreckMath.Seconds(WreckMath.Force("Mwood_regular", 225, false), 100);
        var brick = WreckMath.Seconds(WreckMath.Force("Mbrick", 1200, false), 100);
        Assert.True(wood < brick);
        Assert.True(double.IsPositiveInfinity(WreckMath.Seconds(WreckMath.Force("Mconcrete", 2500, false), 1000)));
        Assert.True(WreckMath.Seconds(WreckMath.Force("MtreeWoodFull", 1200, true), 107) < 3);
    }

    [Fact]
    public void AFastSwingBreaksWhatASlowOneCannot()
    {
        var wood = WreckMath.Force("Mwood_regular", 225, false);
        Assert.Equal(0, WreckMath.Through(0.2, 90, wood));
        var after = WreckMath.Through(1.0, 90, wood);
        Assert.InRange(after, 0.5, 0.99);
        Assert.Equal(0, WreckMath.Through(1.0, 90, double.PositiveInfinity));
    }

    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(true, false, true, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, true, false)]
    public void TraderProtectionGuardsClaimsToo(bool protection, bool trader, bool claimed, bool spared) =>
        Assert.Equal(spared, WreckMath.Spared(protection, trader, claimed));
}
