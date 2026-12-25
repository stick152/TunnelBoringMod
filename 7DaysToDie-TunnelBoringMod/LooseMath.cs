using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>Whether a piece is left hanging in the air (game-free).</summary>
    public static class LooseMath
    {
        public enum Cell { Empty, Solid, Ground }

        /// <summary>A clump touching this many cells or more is taken for part of something that stands.</summary>
        public const int Most = 60;

        /// <summary>
        /// The cells joined face to face with this one, when they are few and none of them is ground: a clump hanging in the air. Null when
        /// it stands. Cells found to stand are remembered in <paramref name="standing"/>, to save looking again.
        /// </summary>
        public static List<(int X, int Y, int Z)> Clump((int X, int Y, int Z) from, System.Func<(int X, int Y, int Z), Cell> at, HashSet<(int, int, int)> standing)
        {
            if (at(from) != Cell.Solid || standing.Contains(from))
            {
                return null;
            }

            var found = new List<(int X, int Y, int Z)> { from };
            var seen = new HashSet<(int, int, int)> { from };
            for (var i = 0; i < found.Count; i++)
            {
                var (x, y, z) = found[i];
                foreach (var next in new[] { (x + 1, y, z), (x - 1, y, z), (x, y + 1, z), (x, y - 1, z), (x, y, z + 1), (x, y, z - 1) })
                {
                    if (seen.Contains(next))
                    {
                        continue;
                    }

                    var cell = at(next);
                    if (cell == Cell.Empty)
                    {
                        continue;
                    }

                    if (cell == Cell.Ground || standing.Contains(next) || found.Count >= Most)
                    {
                        standing.UnionWith(seen);
                        return null;
                    }

                    seen.Add(next);
                    found.Add(next);
                }
            }

            return found;
        }
    }
}
