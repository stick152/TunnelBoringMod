using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// Whether the forklift's tines are in a pallet's slots, judged on the pallet's own mesh: thin lines along where the tines are must
    /// meet nothing, and lines straight up from them must meet the deck. No game types: unit-tested.
    /// </summary>
    internal static class PalletFit
    {
        /// <summary>How far along the line (in lengths of d) the first triangle is, up to <paramref name="max"/>; -1 if none.</summary>
        internal static double Hit(double[] from, double[] d, double max, float[] points, int[] triangles)
        {
            var nearest = -1.0;
            for (var i = 0; i + 2 < triangles.Length; i += 3)
            {
                int a = triangles[i] * 3, b = triangles[i + 1] * 3, c = triangles[i + 2] * 3;
                double e1x = points[b] - points[a], e1y = points[b + 1] - points[a + 1], e1z = points[b + 2] - points[a + 2];
                double e2x = points[c] - points[a], e2y = points[c + 1] - points[a + 1], e2z = points[c + 2] - points[a + 2];
                double px = d[1] * e2z - d[2] * e2y, py = d[2] * e2x - d[0] * e2z, pz = d[0] * e2y - d[1] * e2x;
                var det = e1x * px + e1y * py + e1z * pz;
                if (Math.Abs(det) < 1e-12) continue;
                double tx = from[0] - points[a], ty = from[1] - points[a + 1], tz = from[2] - points[a + 2];
                var u = (tx * px + ty * py + tz * pz) / det;
                if (u < 0 || u > 1) continue;
                double qx = ty * e1z - tz * e1y, qy = tz * e1x - tx * e1z, qz = tx * e1y - ty * e1x;
                var v = (d[0] * qx + d[1] * qy + d[2] * qz) / det;
                if (v < 0 || u + v > 1) continue;
                var t = (e2x * qx + e2y * qy + e2z * qz) / det;
                if (t >= 0 && t <= max && (nearest < 0 || t < nearest)) nearest = t;
            }

            return nearest;
        }
    }
}
