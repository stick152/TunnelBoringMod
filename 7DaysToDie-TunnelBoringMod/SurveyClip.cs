using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>The survey never goes past the edge of the world: an outline is cut to the world's box (no game types, so it can be tested).</summary>
    internal static class SurveyClip
    {
        /// <summary>The polygon cut to the box (Sutherland-Hodgman). Fewer than three corners left means the outline is wholly outside.</summary>
        public static void ToBox(IList<double> xs, IList<double> zs, double minX, double minZ, double maxX, double maxZ, out List<double> outX, out List<double> outZ)
        {
            var px = new List<double>(xs);
            var pz = new List<double>(zs);
            for (var edge = 0; edge < 4; edge++)
            {
                var nx = new List<double>();
                var nz = new List<double>();
                for (var i = 0; i < px.Count; i++)
                {
                    var j = (i + 1) % px.Count;
                    var ain = Inside(edge, px[i], pz[i], minX, minZ, maxX, maxZ);
                    var bin = Inside(edge, px[j], pz[j], minX, minZ, maxX, maxZ);
                    if (ain != bin)
                    {
                        double ix, iz;
                        Cross(edge, px[i], pz[i], px[j], pz[j], minX, minZ, maxX, maxZ, out ix, out iz);
                        nx.Add(ix);
                        nz.Add(iz);
                    }

                    if (bin)
                    {
                        nx.Add(px[j]);
                        nz.Add(pz[j]);
                    }
                }

                px = nx;
                pz = nz;
                if (px.Count == 0)
                {
                    break;
                }
            }

            outX = px;
            outZ = pz;
        }

        private static bool Inside(int edge, double x, double z, double minX, double minZ, double maxX, double maxZ)
        {
            return edge == 0 ? x >= minX : edge == 1 ? x <= maxX : edge == 2 ? z >= minZ : z <= maxZ;
        }

        private static void Cross(int edge, double ax, double az, double bx, double bz, double minX, double minZ, double maxX, double maxZ, out double x, out double z)
        {
            if (edge < 2)
            {
                x = edge == 0 ? minX : maxX;
                var t = (x - ax) / (bx - ax);
                z = az + t * (bz - az);
            }
            else
            {
                z = edge == 2 ? minZ : maxZ;
                var t = (z - az) / (bz - az);
                x = ax + t * (bx - ax);
            }
        }

        /// <summary>True when the whole chunk (16 x 16 columns from cx*16, cz*16) lies inside the box.</summary>
        public static bool ChunkInside(int cx, int cz, double minX, double minZ, double maxX, double maxZ)
        {
            return cx * 16 >= minX && cz * 16 >= minZ && cx * 16 + 16 <= maxX && cz * 16 + 16 <= maxZ;
        }
    }
}
