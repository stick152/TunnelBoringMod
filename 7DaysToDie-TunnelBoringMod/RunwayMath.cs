using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>The arithmetic of the runway tool, with no game types: which columns a strip covers, what level it is cut or filled to, and what each column needs.</summary>
    internal static class RunwayMath
    {
        public struct Column
        {
            public int X, Z;
            public float Along, Across; // metres from the start along the heading, and to its right
            public bool OnStrip;        // inside the strip itself (else only in the clearing margin round it)
            public float Dist;          // metres outside the strip's rectangle (0 on it)
            public float Edge;          // the along distance clamped to the strip's length: where on the strip the nearest point is
        }

        public const float Margin = 3f;   // trees and the like are cleared this far out from the strip's edges and ends
        public const int MaxCut = 8;      // the deepest cut or fill a column may need, in blocks
        public const int Clearance = 24;  // blocks of air over the strip

        /// <summary>The columns of a strip that starts at (sx, sz) and runs <paramref name="length"/> metres along a compass heading (degrees, 0 = +Z, 90 = +X), <paramref name="width"/> wide, with the margin round it.</summary>
        public const float FalloffWidth = 40f;  // the widest the falloff band beyond the margin can be (the ground that is read and loaded for a build covers this much)
        public const float FalloffMin = 12f;    // and the narrowest
        public const float FalloffSlope = 0.22f; // the falloff is made wide enough that the ground blends back at this much rise per metre on average (about 1 in 4.5; the steepest part of the smooth blend is 1.5 times that)

        /// <summary>Metres from a point to the centre line of a strip (0 anywhere along it).</summary>
        public static float DistanceToStrip(float sx, float sz, float heading, float length, float x, float z)
        {
            var r = heading * Math.PI / 180.0;
            double ax = Math.Sin(r), az = Math.Cos(r), dx = x - sx, dz = z - sz;
            var along = Math.Max(0.0, Math.Min(length, dx * ax + dz * az));
            double ex = dx - ax * along, ez = dz - az * along;
            return (float)Math.Sqrt(ex * ex + ez * ez);
        }

        /// <summary>How wide the falloff is for a site where the ground beside the strip is <paramref name="delta"/> blocks off the paving's level at the worst: just wide enough for <see cref="FalloffSlope"/>, between <see cref="FalloffMin"/> and <paramref name="max"/>.</summary>
        public static float FalloffFor(float delta, float max)
        {
            return Math.Min(max, Math.Max(FalloffMin, delta / FalloffSlope));
        }

        public static List<Column> Footprint(float sx, float sz, float heading, float length, float width)
        {
            return Footprint(sx, sz, heading, length, width, 0f);
        }

        /// <summary>The same with a falloff: columns out to <see cref="Margin"/> + <paramref name="falloff"/> metres from the strip's rectangle (rounded at the corners). With no falloff the margin is the old square one.</summary>
        public static List<Column> Footprint(float sx, float sz, float heading, float length, float width, float falloff)
        {
            var r = heading * (float)Math.PI / 180f;
            float ax = (float)Math.Sin(r), az = (float)Math.Cos(r);   // along
            float cx = az, cz = -ax;                                   // across: to the right of the heading
            var reach = length + Margin + falloff + width / 2f + Margin + falloff;
            var list = new List<Column>();
            for (var x = (int)Math.Floor(sx - reach); x <= (int)Math.Ceiling(sx + reach); x++)
            {
                for (var z = (int)Math.Floor(sz - reach); z <= (int)Math.Ceiling(sz + reach); z++)
                {
                    float dx = x + 0.5f - sx, dz = z + 0.5f - sz;
                    var along = dx * ax + dz * az;
                    var across = dx * cx + dz * cz;
                    var onStrip = along >= 0f && along < length && Math.Abs(across) <= width / 2f;
                    var outAlong = Math.Max(0f, Math.Max(-along, along - length));
                    var outAcross = Math.Max(0f, Math.Abs(across) - width / 2f);
                    var dist = (float)Math.Sqrt(outAlong * outAlong + outAcross * outAcross);
                    var near = falloff > 0f ? dist <= Margin + falloff : along >= -Margin && along < length + Margin && Math.Abs(across) <= width / 2f + Margin;
                    if (near)
                    {
                        list.Add(new Column { X = x, Z = z, Along = along, Across = across, OnStrip = onStrip, Dist = onStrip ? 0f : dist, Edge = Math.Max(0f, Math.Min(length, along)) });
                    }
                }
            }

            return list;
        }

        /// <summary>The height the ground is brought to this far outside the strip: the paving's own height out to the margin (a level shoulder), then a smooth blend (zero slope at both ends) back to the natural height over <paramref name="falloff"/> metres.</summary>
        public static float FalloffSurface(float natural, float pave, float dist, float falloff)
        {
            if (dist <= Margin || falloff <= 0f)
            {
                return pave;
            }

            var t = Math.Min(1f, (dist - Margin) / falloff);
            var w = 1f - t * t * (3f - 2f * t);
            return natural + (pave - natural) * w;
        }

        public const float BatterSlope = 0.25f;                                  // a shoulder's side slope: 1 in 4 (cut banks and fill embankments of a road or an airfield are graded about this gently)
        public const float BatterReach = MaxCut / BatterSlope;                   // how far out a batter can run before it meets the ground: the deepest cut or fill over the slope

        /// <summary>
        /// The height the ground beside a finished strip is graded to, <paramref name="dist"/> metres outside its rectangle: level with the paving out to the margin (the shoulder), then no higher than a cut bank
        /// and no lower than a fill embankment at <see cref="BatterSlope"/> from there, and the ground's own height wherever it is already inside that. Grading is idempotent (grade the result again and nothing
        /// changes), which is what lets a worksite measure the stage from the world.
        /// </summary>
        public static float BatterSurface(float natural, float pave, float dist)
        {
            var reach = BatterSlope * Math.Max(0f, dist - Margin);
            return Math.Max(pave - reach, Math.Min(pave + reach, natural));
        }

        /// <summary>The level the strip is made to: the middle value of the surfaces under it (a flat strip needs the least cutting and filling when it sits at the median).</summary>
        public static int Level(IList<int> surfaces)
        {
            if (surfaces.Count == 0)
            {
                return 0;
            }

            var sorted = new List<int>(surfaces);
            sorted.Sort();
            return sorted[sorted.Count / 2];
        }

        public const float DefaultSlope = 0.015f; // 1.5 %: a real runway follows the land along its length, up to about this much, instead of being cut dead flat
        public const float MostSlope = 0.03f;

        /// <summary>The line the paving follows along the strip: the least-squares slope of the surfaces against the distance along (limited to +-<paramref name="maxSlope"/>, 0 for dead flat), and the base level that cuts and fills the least with that slope.</summary>
        public static void Profile(IList<float> alongs, IList<int> surfaces, float maxSlope, out float baseLevel, out float slope)
        {
            slope = 0f;
            var n = surfaces.Count;
            if (n == 0)
            {
                baseLevel = 0f;
                return;
            }

            if (maxSlope > 0f)
            {
                double ma = 0, ms = 0;
                for (var i = 0; i < n; i++)
                {
                    ma += alongs[i];
                    ms += surfaces[i];
                }

                ma /= n;
                ms /= n;
                double num = 0, den = 0;
                for (var i = 0; i < n; i++)
                {
                    num += (alongs[i] - ma) * (surfaces[i] - ms);
                    den += (alongs[i] - ma) * (alongs[i] - ma);
                }

                slope = den > 1e-9 ? (float)(num / den) : 0f;
                slope = Math.Max(-maxSlope, Math.Min(maxSlope, slope));
            }

            var rest = new List<float>(n);
            for (var i = 0; i < n; i++)
            {
                rest.Add(surfaces[i] - slope * alongs[i]);
            }

            rest.Sort();
            baseLevel = rest[n / 2];
        }

        /// <summary>The top cell of the paving at this distance along the strip.</summary>
        public static int LevelAt(float baseLevel, float slope, float along)
        {
            return (int)Math.Floor(OnGrid(baseLevel + slope * along, slope) + 0.5f);
        }

        /// <summary>How long the paving takes to climb one block where the grade is gentler than one block over this many metres.</summary>
        public const float RampLength = 16f;

        /// <summary>
        /// The paving's height for a design height on a grade of <paramref name="slope"/>: on the block grid (a whole number is a block face, where a building block sits flush),
        /// with each change of one block spread over <see cref="RampLength"/> metres. A grade steeper than that has no room for a flat and is left as designed.
        /// </summary>
        public static float OnGrid(float height, float slope)
        {
            var n = (float)Math.Floor(height);
            var f = height - n;
            var half = Math.Min(0.5f, RampLength * Math.Abs(slope) / 2f);
            if (half <= 0f)
            {
                return f < 0.5f ? n : n + 1f;
            }

            return n + Math.Max(0f, Math.Min(1f, (f - 0.5f) / (2f * half) + 0.5f));
        }

        /// <summary>
        /// The densities that put the terrain surface at a fractional height, the way the game's own generator does (height + 0.5 = cell + fraction: the cell gets -128 x fraction, the cell over it 127 x (1 - fraction)).
        /// Whole-block paving steps instead: a gentle grade turns into one-block ridges across the strip.
        /// </summary>
        public static void Densities(float surface, out int cell, out sbyte paveDensity, out sbyte airDensity)
        {
            var h = surface + 0.5f;
            cell = (int)Math.Floor(h);
            var f = h - cell;
            if (Math.Abs(f - 0.5f) < 0.001f)
            {
                // on the grid: the full values the game gives the ground under a placed block, so putting one down moves nothing
                paveDensity = sbyte.MinValue;
                airDensity = sbyte.MaxValue;
                return;
            }

            paveDensity = (sbyte)Math.Max(-128, Math.Min(-1, Math.Round(-128f * f)));
            airDensity = (sbyte)Math.Max(1, Math.Min(127, Math.Round(127f * (1f - f))));
        }

        /// <summary>The surface height (as <see cref="Densities"/> takes it) in a cell of density <paramref name="top"/> (below zero) under one of density <paramref name="over"/> (above zero): where the mesher puts it between the two.</summary>
        public static float SurfaceFrom(int cell, sbyte top, sbyte over)
        {
            if (top >= 0)
            {
                return cell - 0.5f;
            }

            var above = over > 0 ? over : 127f * (1f + top / 128f);
            return cell - 0.5f + -top / (above - top);
        }

        /// <summary>What one column of the strip needs, for a surface at <paramref name="surface"/> (the top terrain cell), a level <paramref name="level"/> and the highest block of anything <paramref name="top"/>.</summary>
        public static void Needs(int surface, int level, int top, out int fillFrom, out int fillTo, out int clearFrom, out int clearTo)
        {
            // fill: from the cell over the surface up to under the paving; the paving is the cell at the level; everything above the level is cleared (cut ground, trees, anything)
            fillFrom = surface + 1;
            fillTo = level - 1;
            clearFrom = level + 1;
            clearTo = Math.Max(top, surface);
        }

        /// <summary>How many blocks this column is cut or filled: positive filled, negative cut.</summary>
        public static int Depth(int surface, int level)
        {
            return level - surface;
        }

        /// <summary>True when this column is beyond what the tool will cut or fill.</summary>
        public static bool TooDeep(int surface, int level)
        {
            return Math.Abs(Depth(surface, level)) > MaxCut;
        }
    }
}
