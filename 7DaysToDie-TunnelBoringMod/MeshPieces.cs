using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>The separate shells of a triangle mesh: triangles that share a corner position belong together. No game types (unit-tested).</summary>
    internal static class MeshPieces
    {
        internal sealed class Piece
        {
            public int Triangles;
            public readonly List<int> Corners = new List<int>();   // its vertex numbers, three per triangle
            public float[] Lo = { float.MaxValue, float.MaxValue, float.MaxValue };
            public float[] Hi = { float.MinValue, float.MinValue, float.MinValue };
        }

        /// <summary>positions: x y z per vertex. Corners within <paramref name="weld"/> count as one (seams duplicate vertices). Largest piece first.</summary>
        internal static List<Piece> Find(float[] positions, int[] triangles, float weld)
        {
            var parent = new int[positions.Length / 3];
            var first = new Dictionary<(long, long, long), int>();
            for (var v = 0; v < parent.Length; v++)
            {
                var key = ((long)Math.Round(positions[v * 3] / weld), (long)Math.Round(positions[v * 3 + 1] / weld), (long)Math.Round(positions[v * 3 + 2] / weld));
                if (first.TryGetValue(key, out var same)) parent[v] = same;
                else first[key] = parent[v] = v;
            }

            int Root(int v)
            {
                while (parent[v] != v) v = parent[v] = parent[parent[v]];
                return v;
            }

            for (var t = 0; t + 2 < triangles.Length; t += 3)
            {
                var a = Root(triangles[t]);
                parent[Root(triangles[t + 1])] = a;
                parent[Root(triangles[t + 2])] = a;
            }

            var pieces = new Dictionary<int, Piece>();
            for (var t = 0; t + 2 < triangles.Length; t += 3)
            {
                var root = Root(triangles[t]);
                if (!pieces.TryGetValue(root, out var piece)) pieces[root] = piece = new Piece();
                piece.Triangles++;
                for (var corner = 0; corner < 3; corner++)
                {
                    piece.Corners.Add(triangles[t + corner]);
                    for (var axis = 0; axis < 3; axis++)
                    {
                        var at = positions[triangles[t + corner] * 3 + axis];
                        piece.Lo[axis] = Math.Min(piece.Lo[axis], at);
                        piece.Hi[axis] = Math.Max(piece.Hi[axis], at);
                    }
                }
            }

            var list = new List<Piece>(pieces.Values);
            list.Sort((a, b) => b.Triangles.CompareTo(a.Triangles));
            return list;
        }
    }
}
