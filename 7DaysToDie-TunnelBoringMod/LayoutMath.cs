using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>The arithmetic of a runway layout (a strip laid out on the map before it is built), with no game types: its heading and length from two points, and the 8 x 8 block cells of ground its site covers (strip, margin and falloff), which are what "read" is counted in.</summary>
    internal static class LayoutMath
    {
        public const int Cell = 8;               // the ground is read in cells of this many blocks a side, aligned to the world grid (a cell never straddles a chunk)
        public const float MinLength = 30f, MaxLength = 1000f;

        public static long Key(int gx, int gz)
        {
            return ((long)gx << 32) ^ (uint)gz;
        }

        public static int CellOf(float world)
        {
            return (int)Math.Floor(world / Cell);
        }

        /// <summary>Compass heading (degrees, 0 = +Z, 90 = +X) and length (metres) of the line from the first point to the second.</summary>
        public static void Geometry(float x0, float z0, float x1, float z1, out float heading, out float length)
        {
            float dx = x1 - x0, dz = z1 - z0;
            length = (float)Math.Sqrt(dx * dx + dz * dz);
            var h = Math.Atan2(dx, dz) * 180.0 / Math.PI;
            heading = (float)(h < 0 ? h + 360.0 : h);
        }

        /// <summary>Null when the length is allowed, else what is wrong with it.</summary>
        public static string LengthProblem(float length)
        {
            if (length < MinLength)
            {
                return "short by " + Math.Ceiling(MinLength - length).ToString("0") + " m";
            }

            return length > MaxLength ? "over by " + Math.Ceiling(length - MaxLength).ToString("0") + " m" : null;
        }

        /// <summary>The cells (as keys) the site of the strip touches: the strip, its margin and the falloff band.</summary>
        public static List<long> SiteCells(float x0, float z0, float x1, float z1, float width)
        {
            float heading, length;
            Geometry(x0, z0, x1, z1, out heading, out length);
            var seen = new HashSet<long>();
            var list = new List<long>();
            foreach (var c in RunwayMath.Footprint(x0, z0, heading, length, width, RunwayMath.FalloffWidth))
            {
                var key = Key(c.X >> 3, c.Z >> 3);
                if (seen.Add(key))
                {
                    list.Add(key);
                }
            }

            return list;
        }

        public const float SpotSpacing = 20f;   // metres between the survey spots along the centre line
        public const float ReadRadius = 56f;    // the ground a spot reads round itself: the widest site is 4.5 + 3 + 40 m either side of the line and a cell's far corner is about 6 m past its centre, so 20 m spacing and this radius leave no cell unread
        public const float StandRadius = 3f;    // how close to a spot's centre the player must stand

        /// <summary>The spots along the centre line, both end points included, about <see cref="SpotSpacing"/> apart.</summary>
        public static List<float[]> Spots(float x0, float z0, float x1, float z1)
        {
            float heading, length;
            Geometry(x0, z0, x1, z1, out heading, out length);
            var n = Math.Max(2, (int)Math.Ceiling(length / SpotSpacing) + 1);
            var list = new List<float[]>();
            for (var i = 0; i < n; i++)
            {
                var t = n == 1 ? 0f : (float)i / (n - 1);
                list.Add(new[] { x0 + (x1 - x0) * t, z0 + (z1 - z0) * t });
            }

            return list;
        }

        /// <summary>The cells (of those given) whose centre is within <paramref name="radius"/> of the point.</summary>
        public static List<long> CellsWithin(IList<long> cells, float x, float z, float radius)
        {
            var near = new List<long>();
            foreach (var k in cells)
            {
                float cx = ((int)(k >> 32)) * Cell + Cell / 2f, cz = ((int)(k & 0xFFFFFFFFL)) * Cell + Cell / 2f;
                if ((cx - x) * (cx - x) + (cz - z) * (cz - z) <= radius * radius)
                {
                    near.Add(k);
                }
            }

            return near;
        }

        /// <summary>The two edge points of the strip abeam a spot (left of the heading first, then right): where the stakes of that spot stand.</summary>
        public static float[] Stakes(float x0, float z0, float x1, float z1, float width, float sx, float sz)
        {
            float heading, length;
            Geometry(x0, z0, x1, z1, out heading, out length);
            var r = heading * Math.PI / 180.0;
            float rx = (float)Math.Cos(r) * width / 2f, rz = -(float)Math.Sin(r) * width / 2f; // to the right of the heading
            return new[] { sx - rx, sz - rz, sx + rx, sz + rz };
        }

        /// <summary>The share (0 to 1) of the cells for which <paramref name="isRead"/> is true.</summary>
        public static float Fraction(IList<long> cells, Func<long, bool> isRead)
        {
            if (cells.Count == 0)
            {
                return 0f;
            }

            var n = 0;
            foreach (var k in cells)
            {
                if (isRead(k))
                {
                    n++;
                }
            }

            return (float)n / cells.Count;
        }
    }
}
