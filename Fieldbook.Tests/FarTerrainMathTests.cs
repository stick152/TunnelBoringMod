using TunnelBoringMod;
using Xunit;

public class FarTerrainMathTests
{
    [Fact]
    public void SurfaceSitsWhereDensityCrossesZero()
    {
        Assert.Equal(11f, FarTerrainMath.SurfaceY(10, -128, 127), 1);
        Assert.Equal(10.75f, FarTerrainMath.SurfaceY(10, -32, 96), 2);
        Assert.Equal(11f, FarTerrainMath.SurfaceY(10, 0, 127), 2);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(511, 0, 255)]
    [InlineData(512, 1, 0)]
    [InlineData(-2, -1, 255)]
    [InlineData(-512, -1, 0)]
    public void WorldMapsToTileAndSample(int world, int tile, int index)
    {
        Assert.Equal(tile, FarTerrainMath.Tile(world));
        Assert.Equal(index, FarTerrainMath.Index(world));
    }

    [Fact]
    public void LoweredUnderAStandingThingKeepsTheWorldsGround()
    {
        var original = 60f / 256f;
        var lower = 55f / 256f;
        Assert.True(FarTerrainMath.BuiltOver(lower, original, 70));
        Assert.False(FarTerrainMath.BuiltOver(lower, original, 56));
        Assert.False(FarTerrainMath.BuiltOver(original, lower, 70));
    }

    [Fact]
    public void CellIsPavedWhenHalfOfItIs()
    {
        const byte none = FarTerrainMath.Unpaved, asphalt = FarTerrainMath.Asphalt, gravel = FarTerrainMath.Gravel, concrete = FarTerrainMath.Concrete;
        Assert.Equal(none, FarTerrainMath.CellPaint(asphalt, none, none, none));
        Assert.Equal(asphalt, FarTerrainMath.CellPaint(asphalt, asphalt, none, none));
        Assert.Equal(gravel, FarTerrainMath.CellPaint(gravel, gravel, concrete, none));
        Assert.Equal(concrete, FarTerrainMath.CellPaint(concrete, concrete, concrete, asphalt));
        Assert.Equal(asphalt, FarTerrainMath.PaintOf(10));
        Assert.Equal(none, FarTerrainMath.PaintOf(2));
    }

    [Fact]
    public void RecordSurvivesItsLine()
    {
        var values = new float[FarTerrainMath.Samples];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = i / 100f;
        }

        Assert.True(FarTerrainMath.TryParse(FarTerrainMath.Line(-3, 7, values), out var x, out var z, out var read, out var unpaved));
        Assert.False(FarTerrainMath.AnyPaint(unpaved));
        Assert.Equal(-3, x);
        Assert.Equal(7, z);
        Assert.Equal(values[40], read[40], 3);
        Assert.False(FarTerrainMath.TryParse("1 2 nonsense!", out _, out _, out _, out _));
        var paint = new byte[FarTerrainMath.Samples];
        paint[9] = FarTerrainMath.Gravel;
        Assert.True(FarTerrainMath.TryParse(FarTerrainMath.Line(1, 2, values, paint), out _, out _, out _, out var painted));
        Assert.Equal(paint, painted);
    }
}
