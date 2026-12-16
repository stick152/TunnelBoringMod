using TunnelBoringMod;
using Xunit;

public class SurveyCoverTests
{
    [Fact]
    public void SetKeepsTheDeeperReading()
    {
        var m = new CoverMap();
        var k = CoverMap.Key(3, -4);
        m.Set(k, 2);
        m.Set(k, 1);
        Assert.Equal(2, m.TierOf(k));
        Assert.True(m.Has(k, 2));
        Assert.True(m.Has(k, 1));
    }

    [Fact]
    public void ABasicChunkIsNotDeep()
    {
        var m = new CoverMap();
        var k = CoverMap.Key(0, 0);
        m.Set(k, 1);
        Assert.True(m.Contains(k));
        Assert.False(m.Has(k, 2));
        Assert.Equal(0, m.TierOf(CoverMap.Key(1, 1)));
    }

    [Fact]
    public void LinesRoundTripWithNegativeChunks()
    {
        var m = new CoverMap();
        for (var cz = -201; cz <= -190; cz++) m.Set(CoverMap.Key(-7, cz), 1);
        m.Set(CoverMap.Key(-7, -150), 2);
        m.Set(CoverMap.Key(5, 9), 2);
        m.Set(CoverMap.Key(5, 10), 2);
        var lines = m.ToLines();
        var back = new CoverMap();
        foreach (var l in lines) Assert.True(back.AddLine(l.Split('\t'), 1));
        Assert.Equal(m.Count, back.Count);
        Assert.Equal(1, back.TierOf(CoverMap.Key(-7, -195)));
        Assert.Equal(2, back.TierOf(CoverMap.Key(-7, -150)));
        Assert.Equal(2, back.TierOf(CoverMap.Key(5, 10)));
        Assert.Equal(0, back.TierOf(CoverMap.Key(5, 11)));
    }

    [Fact]
    public void OldPlanFileLinesTakeTheFilesDepth()
    {
        var m = new CoverMap();
        Assert.True(m.AddLine("K\t4\t-3-2\t8-8".Split('\t'), 2));
        Assert.Equal(2, m.TierOf(CoverMap.Key(4, -3)));
        Assert.Equal(2, m.TierOf(CoverMap.Key(4, 2)));
        Assert.Equal(2, m.TierOf(CoverMap.Key(4, 8)));
        Assert.Equal(0, m.TierOf(CoverMap.Key(4, 3)));
        Assert.Equal(7, m.Count);
    }

    [Fact]
    public void BrokenAndForeignLinesAreRefused()
    {
        var m = new CoverMap();
        Assert.False(m.AddLine("Q\tx\t1\t1-2".Split('\t'), 1));
        Assert.False(m.AddLine("Q\t1\t1\t12".Split('\t'), 1));
        Assert.False(m.AddLine("G\t1\t2\t3".Split('\t'), 1));
        Assert.Equal(0, m.Count);
    }
}
