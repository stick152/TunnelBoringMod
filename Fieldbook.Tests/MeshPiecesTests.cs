using TunnelBoringMod;
using Xunit;

public class MeshPiecesTests
{
    [Fact]
    public void Triangles_joined_by_position_are_one_piece_and_apart_ones_are_not()
    {
        // two triangles sharing an edge through duplicated (seam) vertices, and one far away
        var positions = new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0, 1, 0, 0, 0, 1, 0, 1, 1, 0, 5, 0, 0, 6, 0, 0, 5, 1, 0 };
        var pieces = MeshPieces.Find(positions, new[] { 0, 1, 2, 3, 5, 4, 6, 7, 8 }, 0.001f);

        Assert.Equal(2, pieces.Count);
        Assert.Equal(2, pieces[0].Triangles);
        Assert.Equal(1, pieces[1].Triangles);
        Assert.Equal(5f, pieces[1].Lo[0]);
        Assert.Equal(6f, pieces[1].Hi[0]);
    }
}
