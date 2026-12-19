using TunnelBoringMod;
using Xunit;

public class PlanChainTests
{
    private static ChainPoint P(int x, int z) { return new ChainPoint(x, 64, z); }

    private static PlanChain Three()
    {
        var c = new PlanChain();
        c.AddNode(P(0, 0));
        c.AddNode(P(100, 0));
        c.AddNode(P(100, 200));
        return c;
    }

    [Fact]
    public void OldTwoPointPlanBecomesTwoNodesAndOneLeg()
    {
        var c = PlanChain.FromTwoPoints(P(0, 0), true, P(30, 40), ChainLeg.Runway, 9f, "chosen", "route", "prog");
        Assert.Equal(2, c.Nodes.Count);
        Assert.Single(c.Legs);
        Assert.Equal(ChainLeg.Runway, c.Legs[0].Mode);
        Assert.Equal(9f, c.Legs[0].Width);
        Assert.Equal(ChainLeg.Chosen, c.Legs[0].Status);
        Assert.Equal("route", c.Legs[0].Route);
        Assert.Equal(50.0, c.Length, 6);
        Assert.Equal("", c.Check());
    }

    [Fact]
    public void OldPlanWithNoEndIsOneNode()
    {
        var c = PlanChain.FromTwoPoints(P(5, 5), false, P(0, 0), ChainLeg.Tunnel, 0f, "draft", "", "");
        Assert.Single(c.Nodes);
        Assert.False(c.HasEnd);
        Assert.Equal(ChainLeg.Draft, c.Status);
    }

    [Theory]
    [InlineData("built", ChainLeg.Built)]
    [InlineData("bored", ChainLeg.Built)]
    [InlineData("chosen", ChainLeg.Chosen)]
    [InlineData("draft", ChainLeg.Draft)]
    [InlineData("", ChainLeg.Draft)]
    public void OldStatusesMapToLegStatuses(string old, string expected)
    {
        var c = PlanChain.FromTwoPoints(P(0, 0), true, P(10, 0), ChainLeg.Tunnel, 0f, old, "", "");
        Assert.Equal(expected, c.Legs[0].Status);
    }

    [Fact]
    public void AddingNodesChainsLegsAndCopiesTheLastMode()
    {
        var c = new PlanChain();
        c.AddNode(P(0, 0));
        c.AddNode(P(10, 0), ChainLeg.Road, 7f);
        c.AddNode(P(10, 10));
        Assert.Equal(2, c.Legs.Count);
        Assert.Equal(ChainLeg.Road, c.Legs[1].Mode);
        Assert.Equal(7f, c.Legs[1].Width);
        Assert.Equal(c.Nodes[1].Id, c.Legs[1].From);
        Assert.Equal("", c.Check());
        Assert.Equal(20.0, c.Length, 6);
    }

    [Fact]
    public void InsertingAViaBendsTheLegAndResetsIt()
    {
        var c = Three();
        c.Legs[0].Status = ChainLeg.Chosen;
        c.Legs[0].Route = "r";
        Assert.True(c.InsertVia(0, 0, P(50, 30)));
        Assert.Single(c.Legs[0].Vias);
        Assert.Equal(ChainLeg.Draft, c.Legs[0].Status);
        Assert.Equal("", c.Legs[0].Route);
        Assert.Equal(3, c.Anchors(0).Count);
        Assert.Equal(2 * System.Math.Sqrt(50 * 50 + 30 * 30), c.LegLength(0), 6);
    }

    [Fact]
    public void ViaPlaceGoesBetweenTheNearestAnchors()
    {
        var c = new PlanChain();
        c.AddNode(P(0, 0));
        c.AddNode(P(300, 0));
        c.InsertVia(0, 0, P(100, 0));
        c.InsertVia(0, 1, P(200, 0));
        Assert.Equal(0, c.ViaPlace(0, P(50, 5)));
        Assert.Equal(1, c.ViaPlace(0, P(150, 5)));
        Assert.Equal(2, c.ViaPlace(0, P(250, 5)));
    }

    [Fact]
    public void MovingANodeResetsTheLegsAtIt()
    {
        var c = Three();
        c.Legs[0].Status = ChainLeg.Chosen;
        c.Legs[1].Status = ChainLeg.Chosen;
        Assert.True(c.MoveNode(c.Nodes[1].Id, P(90, 10)));
        Assert.Equal(ChainLeg.Draft, c.Legs[0].Status);
        Assert.Equal(ChainLeg.Draft, c.Legs[1].Status);
        Assert.Equal(90, c.Nodes[1].At.X);
    }

    [Fact]
    public void BuiltLegsAreNotEdited()
    {
        var c = Three();
        c.Legs[0].Status = ChainLeg.Built;
        Assert.False(c.MoveNode(c.Nodes[0].Id, P(1, 1)));
        Assert.False(c.MoveNode(c.Nodes[1].Id, P(1, 1)));
        Assert.False(c.DeleteNode(c.Nodes[1].Id));
        Assert.False(c.InsertVia(0, 0, P(5, 5)));
        Assert.False(c.SetMode(0, ChainLeg.Road, 7f));
        Assert.True(c.MoveNode(c.Nodes[2].Id, P(120, 220)));
        Assert.True(c.InsertVia(1, 0, P(110, 100)));
        Assert.Equal(ChainLeg.Built, c.Legs[0].Status);
    }

    [Fact]
    public void DeletingAMiddleNodeJoinsItsLegs()
    {
        var c = Three();
        c.Legs[0].Mode = ChainLeg.Road;
        c.Legs[0].Width = 7f;
        c.InsertVia(0, 0, P(40, 10));
        c.InsertVia(1, 0, P(100, 100));
        Assert.True(c.DeleteNode(c.Nodes[1].Id));
        Assert.Equal(2, c.Nodes.Count);
        Assert.Single(c.Legs);
        Assert.Equal(ChainLeg.Road, c.Legs[0].Mode);
        Assert.Equal(2, c.Legs[0].Vias.Count);
        Assert.Equal(40, c.Legs[0].Vias[0].X);
        Assert.Equal(100, c.Legs[0].Vias[1].X);
        Assert.Equal(c.Nodes[1].Id, c.Legs[0].To);
        Assert.Equal("", c.Check());
    }

    [Fact]
    public void DeletingEndNodesTakesTheirLeg()
    {
        var c = Three();
        Assert.True(c.DeleteNode(c.Nodes[2].Id));
        Assert.Single(c.Legs);
        Assert.True(c.DeleteNode(c.Nodes[0].Id));
        Assert.Empty(c.Legs);
        Assert.Single(c.Nodes);
        Assert.Equal("", c.Check());
        Assert.True(c.DeleteNode(c.Nodes[0].Id));
        Assert.Empty(c.Nodes);
    }

    [Fact]
    public void NodeIdsAreNotReused()
    {
        var c = Three();
        var gone = c.Nodes[2].Id;
        c.DeleteNode(gone);
        var added = c.AddNode(P(0, 500));
        Assert.NotEqual(gone, added.Id);
    }

    [Fact]
    public void StatusComesFromTheLegs()
    {
        var c = Three();
        Assert.Equal(ChainLeg.Draft, c.Status);
        c.Legs[0].Status = ChainLeg.Chosen;
        Assert.Equal(ChainLeg.Draft, c.Status);
        c.Legs[1].Status = ChainLeg.Chosen;
        Assert.Equal(ChainLeg.Chosen, c.Status);
        c.Legs[0].Status = ChainLeg.Built;
        Assert.Equal("building", c.Status);
        Assert.Equal(1, c.NextOpenLeg());
        c.Legs[1].Status = ChainLeg.Built;
        Assert.Equal(ChainLeg.Built, c.Status);
        Assert.Equal(-1, c.NextOpenLeg());
    }

    [Fact]
    public void SwitchingModeResetsTheRoute()
    {
        var c = Three();
        c.Legs[0].Status = ChainLeg.Chosen;
        c.Legs[0].Route = "r";
        Assert.True(c.SetMode(0, ChainLeg.Runway, 9f));
        Assert.Equal(ChainLeg.Runway, c.Legs[0].Mode);
        Assert.Equal(9f, c.Legs[0].Width);
        Assert.Equal("", c.Legs[0].Route);
        Assert.Equal(ChainLeg.Draft, c.Legs[0].Status);
    }

    [Fact]
    public void SaveLinesRoundTrip()
    {
        var c = Three();
        c.Nodes[1].Name = "Jen's\ttrader";
        c.Legs[0].Mode = ChainLeg.Road;
        c.Legs[0].Width = 7.5f;
        c.Legs[0].Status = ChainLeg.Chosen;
        c.Legs[0].Route = "line1\nline2";
        c.InsertVia(1, 0, P(110, 100));
        c.InsertVia(1, 1, P(120, 150));
        c.DeleteNode(c.Nodes[2].Id);
        c.AddNode(P(7, 8));
        var lines = c.ToLines("BD-P01");
        var fields = new System.Collections.Generic.List<string[]>();
        foreach (var l in lines)
        {
            Assert.DoesNotContain("\n", l);
            fields.Add(l.Split('\t'));
        }

        var back = PlanChain.FromLines(fields);
        Assert.NotNull(back);
        Assert.Equal(c.Nodes.Count, back.Nodes.Count);
        Assert.Equal(c.Legs.Count, back.Legs.Count);
        Assert.Equal("Jen's trader", back.Nodes[1].Name);
        Assert.Equal(ChainLeg.Road, back.Legs[0].Mode);
        Assert.Equal(7.5f, back.Legs[0].Width);
        Assert.Equal("line1\nline2", back.Legs[0].Route);
        Assert.Equal(c.Nodes[2].Id, back.Nodes[2].Id);
        Assert.Equal(c.NextNodeId, back.NextNodeId);
        Assert.Equal(c.Length, back.Length, 6);
        Assert.Equal("", back.Check());
    }

    [Fact]
    public void BrokenSaveLinesGiveNull()
    {
        Assert.Null(PlanChain.FromLines(new System.Collections.Generic.List<string[]>()));
        Assert.Null(PlanChain.FromLines(new[] { "PN\tX\tnot a number\t0\t0\t0\tsite\t".Split('\t') }));
        // two nodes but no leg joining them
        Assert.Null(PlanChain.FromLines(new[] { "PN\tX\t1\t0\t0\t0\tsite\t".Split('\t'), "PN\tX\t2\t5\t0\t5\tsite\t".Split('\t') }));
    }

    [Fact]
    public void ASurveyAreaKeepsItsOutlineThroughTheSaveLines()
    {
        var c = new PlanChain();
        c.AddNode(P(50, 40));
        c.First.Outline.Add(new ChainPoint(0, 64, 0));
        c.First.Outline.Add(new ChainPoint(100, 64, 0));
        c.First.Outline.Add(new ChainPoint(100, 64, 80));
        c.First.Outline.Add(new ChainPoint(-5, 64, 80));
        var fields = new System.Collections.Generic.List<string[]>();
        foreach (var l in c.ToLines("BD-A01")) fields.Add(l.Split((char)9));
        var back = PlanChain.FromLines(fields);
        Assert.NotNull(back);
        Assert.Equal(4, back.First.Outline.Count);
        Assert.Equal(-5, back.First.Outline[3].X);
        Assert.Equal(80, back.First.Outline[2].Z);
        Assert.Empty(back.Legs);
    }

    [Fact]
    public void ASaveWithNoOutlineFieldReadsAsNoOutline()
    {
        var old = "PN\tX\t1\t5\t6\t7\tsite\t\t24\twell survey".Split((char)9);
        var back = PlanChain.FromLines(new[] { old });
        Assert.NotNull(back);
        Assert.Empty(back.First.Outline);
        Assert.Equal(24, back.First.Radius);
    }

    [Fact]
    public void ASiteKeepsItsRadiusAndPurposeThroughTheSaveLines()
    {
        var c = new PlanChain();
        c.AddNode(P(10, 20));
        c.First.Radius = 48;
        c.First.Purpose = "well survey";
        var fields = new System.Collections.Generic.List<string[]>();
        foreach (var l in c.ToLines("BD-S01")) fields.Add(l.Split((char)9));
        var back = PlanChain.FromLines(fields);
        Assert.NotNull(back);
        Assert.Equal(48, back.First.Radius);
        Assert.Equal("well survey", back.First.Purpose);
        Assert.Empty(back.Legs);
    }

    [Fact]
    public void OldNodeLinesLoadWithoutARadius()
    {
        var back = PlanChain.FromLines(new[] { "PC\tBD-P01\t2".Split((char)9), "PN\tBD-P01\t1\t5\t64\t6\tsite\t".Split((char)9) });
        Assert.NotNull(back);
        Assert.Equal(0, back.First.Radius);
    }

    [Fact]
    public void ReplaceLegCutsOneLegIntoRoadTunnelRoad()
    {
        var c = new PlanChain();
        c.AddNode(P(0, 0));
        c.AddNode(P(300, 0), ChainLeg.Road, 6f);
        c.AddNode(P(300, 200), ChainLeg.Road, 6f);
        var parts = new System.Collections.Generic.List<PlanChain.LegSpec>
        {
            new PlanChain.LegSpec { Mode = ChainLeg.Road, Width = 6f, To = P(100, 0) },
            new PlanChain.LegSpec { Mode = ChainLeg.Tunnel, Width = 0f, To = P(200, 0) },
            new PlanChain.LegSpec { Mode = ChainLeg.Road, Width = 6f, To = P(300, 0) },
        };
        parts[0].Vias.Add(P(50, 10));
        Assert.True(c.ReplaceLeg(0, parts));
        Assert.Equal(5, c.Nodes.Count);
        Assert.Equal(4, c.Legs.Count);
        Assert.Equal("", c.Check());
        Assert.Equal(ChainLeg.Tunnel, c.Legs[1].Mode);
        Assert.Single(c.Legs[0].Vias);
        Assert.Equal(P(200, 0).X, c.NodeById(c.Legs[1].To).At.X);
        Assert.Equal(c.Nodes[4].Id, c.Legs[3].To); // the leg after kept its end node
        Assert.Equal(c.Legs[2].To, c.Legs[3].From);
    }

    [Fact]
    public void ReplaceLegRefusesABuiltLeg()
    {
        var c = Three();
        c.Legs[0].Status = ChainLeg.Built;
        var parts = new System.Collections.Generic.List<PlanChain.LegSpec> { new PlanChain.LegSpec { To = P(50, 0) }, new PlanChain.LegSpec { To = P(100, 0) } };
        Assert.False(c.ReplaceLeg(0, parts));
        Assert.Equal(3, c.Nodes.Count);
    }

    private static PlanChain RoadOf(params ChainPoint[] vias)
    {
        var c = new PlanChain();
        c.AddNode(P(0, 0));
        c.AddNode(P(300, 0), ChainLeg.Road, 6f);
        c.Legs[0].Vias.AddRange(vias);
        return c;
    }

    [Fact]
    public void MarkSectionCutsARoadIntoRoadTunnelRoad()
    {
        var c = RoadOf();
        string why;
        var i = c.MarkSection(0, P(100, 5), P(200, -5), ChainLeg.Tunnel, 0f, null, out why);
        Assert.Null(why);
        Assert.Equal(1, i);
        Assert.Equal(3, c.Legs.Count);
        Assert.Equal(new[] { ChainLeg.Road, ChainLeg.Tunnel, ChainLeg.Road }, new[] { c.Legs[0].Mode, c.Legs[1].Mode, c.Legs[2].Mode });
        Assert.Equal(0f, c.Legs[1].Width);
        Assert.Equal(6f, c.Legs[2].Width);
        Assert.Equal(100, c.Nodes[1].At.X);
        Assert.Equal(200, c.Nodes[2].At.X);
        Assert.Equal("", c.Check());
    }

    [Fact]
    public void MarkSectionGivesEachPartItsOwnVias()
    {
        var c = RoadOf(P(50, 0), P(150, 0), P(250, 0));
        string why;
        c.MarkSection(0, P(200, 0), P(100, 0), ChainLeg.Tunnel, 0f, null, out why);   // the ends may come in either order
        Assert.Equal(1, c.Legs[0].Vias.Count);
        Assert.Equal(1, c.Legs[1].Vias.Count);
        Assert.Equal(150, c.Legs[1].Vias[0].X);
        Assert.Equal(1, c.Legs[2].Vias.Count);
        Assert.Equal(250, c.Legs[2].Vias[0].X);
    }

    [Fact]
    public void MarkSectionNearAnEndAbsorbsTheLeftover()
    {
        var c = RoadOf();
        string why;
        var i = c.MarkSection(0, P(5, 0), P(200, 0), ChainLeg.Tunnel, 0f, null, out why);
        Assert.Equal(0, i);
        Assert.Equal(2, c.Legs.Count);
        Assert.Equal(ChainLeg.Tunnel, c.Legs[0].Mode);
        Assert.Equal(ChainLeg.Road, c.Legs[1].Mode);
    }

    [Fact]
    public void MarkSectionRefusesATooShortStretchAndABuiltLeg()
    {
        var c = RoadOf();
        string why;
        Assert.Equal(-1, c.MarkSection(0, P(100, 0), P(105, 0), ChainLeg.Tunnel, 0f, null, out why));
        Assert.NotNull(why);
        Assert.Single(c.Legs);
        c.Legs[0].Status = ChainLeg.Built;
        Assert.Equal(-1, c.MarkSection(0, P(100, 0), P(200, 0), ChainLeg.Tunnel, 0f, null, out why));
        Assert.Single(c.Legs);
    }

    [Fact]
    public void APinnedViaSurvivesSavingAndLoadingAndAPlainOneStaysPlain()
    {
        var c = PlanChain.FromTwoPoints(P(0, 0), true, P(300, 0), ChainLeg.Road, 6f, "draft", "", "");
        c.InsertVia(0, 0, P(100, 20));
        c.InsertVia(0, 1, P(200, 30).AsPinned());
        var fields = new System.Collections.Generic.List<string[]>();
        foreach (var l in c.ToLines("BD-P09"))
        {
            fields.Add(l.Split('\t'));
        }

        var back = PlanChain.FromLines(fields);
        Assert.False(back.Legs[0].Vias[0].Pinned);
        Assert.True(back.Legs[0].Vias[1].Pinned);
        Assert.Equal(200, back.Legs[0].Vias[1].X);
    }

    [Fact]
    public void ACutLegKeepsThePinsOfItsParts()
    {
        var c = PlanChain.FromTwoPoints(P(0, 0), true, P(300, 0), ChainLeg.Road, 6f, "draft", "", "");
        c.InsertVia(0, 0, P(250, 10).AsPinned());
        string why;
        c.MarkSection(0, P(60, 0), P(140, 0), ChainLeg.Tunnel, 0f, null, out why);
        Assert.True(c.Legs[2].Vias[0].Pinned);
    }
}
