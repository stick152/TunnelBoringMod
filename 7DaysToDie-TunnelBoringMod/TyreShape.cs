using System;

namespace TunnelBoringMod
{
    /// <summary>
    /// The vanilla digger tyres are modelled sagging: every point near the ground is pushed straight up and bulged out sideways, the rest is a
    /// true circle. This undoes it, column by column along the tyre's length. No game types (unit-tested).
    /// </summary>
    internal static class TyreShape
    {
        private const int Columns = 20;

        /// <summary>
        /// points: x (sideways), y (up), z (along) per vertex of the tyre, changed in place. Returns how much each vertex was stretched
        /// sideways and up (x, y per vertex), for turning its normal.
        /// </summary>
        internal static float[] Round(float[] points, float axleY, float axleZ, float radius)
        {
            var count = points.Length / 3;
            var stretch = new float[count * 2];
            float lo = float.MaxValue, hi = float.MinValue;
            for (var i = 0; i < count; i++)
            {
                stretch[i * 2] = stretch[i * 2 + 1] = 1f;
                if (points[i * 3 + 1] < axleY) continue;   // only the upper half shows the true width
                lo = Math.Min(lo, points[i * 3]);
                hi = Math.Max(hi, points[i * 3]);
            }

            var centre = (lo + hi) / 2f;
            var half = (hi - lo) / 2f;
            var hub = 0.45f * radius;

            // how deep and how wide the sagging tyre is, along its length
            var depth = new float[Columns + 1];
            var width = new float[Columns + 1];
            for (var k = 0; k <= Columns; k++)
            {
                var z = -radius + 2f * radius * k / Columns;
                for (var i = 0; i < count; i++)
                {
                    if (points[i * 3 + 1] >= axleY || Math.Abs(points[i * 3 + 2] - axleZ - z) > radius / Columns * 1.2f) continue;
                    depth[k] = Math.Max(depth[k], axleY - points[i * 3 + 1]);
                    width[k] = Math.Max(width[k], Math.Abs(points[i * 3] - centre));
                }
            }

            float At(float[] table, float z)
            {
                var f = Math.Min(Math.Max((z + radius) / (2f * radius) * Columns, 0f), Columns - 0.0001f);
                var k = (int)f;
                return table[k] + (table[k + 1] - table[k]) * (f - k);
            }

            for (var i = 0; i < count; i++)
            {
                var z = points[i * 3 + 2] - axleZ;
                var down = axleY - points[i * 3 + 1];
                var side = points[i * 3] - centre;
                var outer = down * down + z * z > hub * hub;
                var from = (float)Math.Sqrt(Math.Max(hub * hub - z * z, 0f));   // the hub's edge in this column: stays put
                var sagged = At(depth, z);
                if (down > from && sagged > from)
                {
                    var circle = (float)Math.Sqrt(Math.Max(radius * radius - z * z, 0f));
                    if (circle > sagged)
                    {
                        stretch[i * 2 + 1] = (circle - from) / (sagged - from);
                        points[i * 3 + 1] = axleY - (from + (down - from) * stretch[i * 2 + 1]);
                    }

                    var bulge = At(width, z);
                    if (bulge > half)
                    {
                        var weight = Math.Min((down - from) / (0.35f * (sagged - from)), 1f);
                        stretch[i * 2] = 1f - weight * (1f - half / bulge);
                        side *= stretch[i * 2];
                    }
                }

                if (outer) side = Math.Min(Math.Max(side, -half), half);
                points[i * 3] = centre + side;
            }

            return stretch;
        }
    }
}
