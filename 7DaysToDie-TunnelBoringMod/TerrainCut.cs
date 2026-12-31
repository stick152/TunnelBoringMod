using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// Where the ground's surface stands in a column of cells, and the densities that put it there. A cell's density is sampled at its
    /// middle, -128 full to 127 air, and the surface is drawn where it crosses nothing between two cells. Game-free.
    /// </summary>
    internal static class TerrainCut
    {
        internal const sbyte Full = sbyte.MinValue, Air = sbyte.MaxValue;

        /// <summary>The surface's height, between a solid cell at <paramref name="y"/> and the one above it.</summary>
        internal static double Surface(int y, sbyte solid, sbyte above)
        {
            double down = Math.Max(1, -solid), up = Math.Max(0, (int)above);
            return y + 0.5 + down / (down + up);
        }

        /// <summary>
        /// The cell that carries a surface at <paramref name="height"/>: solid if the surface is in its upper half, air (over a full cell)
        /// if in its lower half. Every cell above it is air.
        /// </summary>
        internal static void Lower(double height, out int y, out bool solid, out sbyte density)
        {
            y = (int)Math.Floor(height);
            var part = height - y;
            solid = part >= 0.5;
            if (solid)
            {
                var into = part - 0.5;     // of the way from this cell's middle to the air's above
                density = (sbyte)Math.Max(Full, Math.Min(-1, Math.Round(-Air * into / (1 - into))));
            }
            else
            {
                var from = part + 0.5;     // of the way from the full cell's middle below to this one's
                density = (sbyte)Math.Max(1, Math.Min(Air, Math.Round(128 / from - 128)));
            }
        }
    }
}
